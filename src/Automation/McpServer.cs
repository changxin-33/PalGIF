using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using Microsoft.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PalGIF.Automation
{
	internal sealed class McpServer
	{
		private static readonly string[] Versions = { "2025-11-25", "2025-06-18", "2025-03-26" };
		private const string SessionHeader = "Mcp-Session-Id";
		private const string VersionHeader = "MCP-Protocol-Version";
		private readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>();
		private readonly Func<string, JObject, CancellationToken, Task<JObject>> desktopCommand;
		private readonly Action exportCompleted;
		private readonly Action<bool> conversionChanged;
		private readonly IWebHost host;
		private readonly int port;
		private bool stopping;

		internal McpServer(int port, Func<string, JObject, CancellationToken, Task<JObject>> desktopCommand,
			Action exportCompleted, Action<bool> conversionChanged)
		{
			this.port = port;
			this.desktopCommand = desktopCommand;
			this.exportCompleted = exportCompleted;
			this.conversionChanged = conversionChanged;
			host = new WebHostBuilder().UseKestrel(options =>
			{
				options.Listen(IPAddress.Loopback, port);
				options.Limits.MaxRequestBodySize = 1024 * 1024;
				options.AddServerHeader = false;
			}).Configure(app => app.Run(Handle)).Build();
			try { host.Start(); }
			catch { host.Dispose(); throw; }
		}

		internal async Task StopAsync()
		{
			lock (sessions)
			{
				stopping = true;
				foreach (var session in sessions.Values) session.Close();
				sessions.Clear();
			}
			try { await host.StopAsync(CancellationToken.None).ConfigureAwait(false); }
			finally { host.Dispose(); }
		}

		private async Task Handle(HttpContext context)
		{
			var request = context.Request;
			var response = context.Response;
			if (request.Path.Value != "/mcp") { response.StatusCode = 404; return; }
			string hostname = request.Host.Host;
			if (request.Host.Port != port || (hostname != "127.0.0.1" && !string.Equals(hostname, "localhost", StringComparison.OrdinalIgnoreCase)))
			{ response.StatusCode = 403; return; }
			if (request.Headers.ContainsKey("Origin") && !string.Equals(request.Headers["Origin"].ToString(),
				"http://" + request.Host.Value, StringComparison.OrdinalIgnoreCase))
			{ response.StatusCode = 403; return; }

			bool delete = HttpMethods.IsDelete(request.Method);
			if (!delete && !HttpMethods.IsPost(request.Method))
			{
				response.Headers["Allow"] = "POST, DELETE";
				response.StatusCode = 405;
				return;
			}
			var version = request.Headers[VersionHeader].ToString();
			if (request.Headers.ContainsKey(VersionHeader) && !Versions.Contains(version))
			{ await Error(context, 400, null, -32600, "Unsupported MCP protocol version"); return; }

			var sessionId = request.Headers[SessionHeader].ToString();
			Session session = null;
			lock (sessions)
			{
				if (stopping) { response.StatusCode = 503; return; }
				if (sessionId.Length > 0 && sessions.TryGetValue(sessionId, out session))
				{
					session.LastUsed = DateTime.UtcNow;
					if (version.Length > 0 && version != session.Version) { response.StatusCode = 400; return; }
					if (delete) { sessions.Remove(sessionId); session.Close(); }
				}
			}
			if (sessionId.Length > 0 && session == null)
			{ await Error(context, 404, null, -32001, "Session not found"); return; }
			if (delete) { response.StatusCode = session == null ? 400 : 204; return; }
			if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType) ||
				!string.Equals(contentType.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase))
			{ response.StatusCode = 415; return; }
			if (!request.GetTypedHeaders().Accept.Any(a => a.Quality != 0 && (a.MediaType.Value == "*/*" ||
				string.Equals(a.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase))))
			{ response.StatusCode = 406; return; }

			JObject message;
			using (var reader = new StreamReader(request.Body, Encoding.UTF8))
			{
				try { message = JObject.Parse(await reader.ReadToEndAsync()); }
				catch (JsonException) { await Error(context, 400, null, -32700, "Invalid JSON-RPC message"); return; }
			}
			var id = message["id"];
			if (message["jsonrpc"]?.Type != JTokenType.String || (string)message["jsonrpc"] != "2.0" ||
				message["method"]?.Type != JTokenType.String ||
				(id != null && id.Type != JTokenType.String && id.Type != JTokenType.Integer))
			{ await Error(context, 400, null, -32600, "Invalid request"); return; }
			var args = message["params"] as JObject;
			if (message["params"] != null && args == null)
			{ await Error(context, 400, id, -32602, "Invalid params"); return; }

			string method = (string)message["method"];
			if (method == "initialize")
			{
				if (id == null || session != null || args?["protocolVersion"]?.Type != JTokenType.String)
				{ await Error(context, 400, id, -32600, "Invalid initialization"); return; }
				string requested = (string)args["protocolVersion"];
				string negotiated = Versions.Contains(requested) ? requested : Versions[0];
				string key = Guid.NewGuid().ToString("N");
				lock (sessions)
				{
					if (stopping) { response.StatusCode = 503; return; }
					var cutoff = DateTime.UtcNow.AddHours(-1);
					foreach (var expired in sessions.Where(s => s.Value.LastUsed < cutoff && s.Value.IsIdle).ToArray())
					{
						sessions.Remove(expired.Key);
						expired.Value.Close();
					}
					sessions.Add(key, new Session(negotiated));
				}
				response.Headers[SessionHeader] = key;
				await Reply(context, id, new JObject {
					["protocolVersion"] = negotiated, ["capabilities"] = new JObject { ["tools"] = new JObject() },
					["serverInfo"] = new JObject { ["name"] = "PalGIF", ["version"] = Program.ProductVersion }
				});
				return;
			}
			if (session == null) { await Error(context, 400, id, -32002, "Initialize the server first"); return; }
			if (id == null)
			{
				if (method == "notifications/cancelled" && args?["requestId"] != null) session.Cancel(args["requestId"]);
				response.StatusCode = 202;
				return;
			}
			switch (method)
			{
				case "ping": await Reply(context, id, new JObject()); return;
				case "tools/list": await Reply(context, id, new JObject { ["tools"] = ToolCatalog.Tools.DeepClone() }); return;
				case "tools/call": await CallTool(context, session, id, args); return;
				default: await Error(context, 200, id, -32601, "Method not found"); return;
			}
		}

		private async Task CallTool(HttpContext context, Session session, JToken id, JObject args)
		{
			if (args?["name"]?.Type != JTokenType.String || (args["arguments"] != null && !(args["arguments"] is JObject)))
			{ await Error(context, 200, id, -32602, "Invalid tool call"); return; }
			string name = (string)args["name"];
			if (!ToolCatalog.Tools.Any(t => (string)t["name"] == name))
			{ await Error(context, 200, id, -32602, "Unknown tool"); return; }
			string key = id.ToString(Formatting.None);
			var cancellation = session.Begin(key, context.RequestAborted);
			if (cancellation == null) { await Error(context, 400, id, -32600, "Session closed or duplicate request ID"); return; }
			try
			{
				string text;
				bool failed = false;
				try
				{
					var arguments = (JObject)args["arguments"] ?? new JObject();
					var result = await MediaTools.Call(name, arguments, cancellation.Token, desktopCommand, exportCompleted, conversionChanged);
					text = result.ToString(Formatting.None);
				}
				catch (Exception ex) { failed = true; text = ex.GetBaseException().Message; }
				await Reply(context, id, new JObject {
					["isError"] = failed, ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text })
				});
			}
			finally { session.End(key); }
		}

		private static Task Reply(HttpContext context, JToken id, JObject result) =>
			Write(context, 200, new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result });

		private static Task Error(HttpContext context, int status, JToken id, int code, string message) =>
			Write(context, status, new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JObject { ["code"] = code, ["message"] = message } });

		private static Task Write(HttpContext context, int status, JObject body)
		{
			context.Response.StatusCode = status;
			context.Response.ContentType = "application/json; charset=utf-8";
			return context.Response.WriteAsync(body.ToString(Formatting.None));
		}

		private sealed class Session
		{
			private readonly Dictionary<string, CancellationTokenSource> pending = new Dictionary<string, CancellationTokenSource>();
			private bool closed;
			internal string Version { get; }
			internal DateTime LastUsed { get; set; } = DateTime.UtcNow;
			internal bool IsIdle { get { lock (pending) return pending.Count == 0; } }

			internal Session(string version) { Version = version; }

			internal CancellationTokenSource Begin(string key, CancellationToken disconnected)
			{
				lock (pending)
				{
					if (closed || pending.ContainsKey(key)) return null;
					var source = CancellationTokenSource.CreateLinkedTokenSource(disconnected);
					pending.Add(key, source);
					return source;
				}
			}

			internal void End(string key)
			{
				lock (pending) { pending[key].Dispose(); pending.Remove(key); }
			}

			internal void Cancel(JToken id)
			{
				lock (pending)
					if (pending.TryGetValue(id.ToString(Formatting.None), out var source)) source.Cancel();
			}

			internal void Close()
			{
				lock (pending)
				{
					closed = true;
					foreach (var source in pending.Values) source.Cancel();
				}
			}
		}
	}
}
