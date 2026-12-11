using System;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using PalGIF.UI;

namespace PalGIF
{
	internal static class Program
	{
		internal static string ProductVersion { get; } =
			typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;

		[STAThread]
		private static int Main(string[] args)
		{
			if (args.Length != 0) return 2;
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);

			string name = @"Local\PalGIF.Desktop." + WindowsIdentity.GetCurrent().User.Value;
			using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Activate"))
			using (var instance = new Mutex(false, name, out bool first))
			{
				if (!first) { activate.Set(); return 0; }
				using (var form = new MainForm())
				{
					RegisteredWaitHandle wait = null;
					form.Shown += (s, e) => wait = ThreadPool.RegisterWaitForSingleObject(activate, (state, timeout) =>
					{
						try { form.BeginInvoke(new Action(form.ActivateDesktop)); }
						catch (InvalidOperationException) { /* Window closed during activation. */ }
					}, null, Timeout.Infinite, false);
					try { Application.Run(form); }
					finally { wait?.Unregister(null); }
				}
			}
			return 0;
		}
	}
}
