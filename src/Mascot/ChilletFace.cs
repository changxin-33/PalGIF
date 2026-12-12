using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Xml;

namespace PalGIF.Mascot
{
	// Each outline was traced from its reference portrait or GIF frame. Corresponding
	// contours use the same winding, start landmark and number of samples.
	internal sealed class ChilletFace
	{
		private enum Part { Mask, LeftWhite, LeftInk, LeftIris, LeftGlint, RightWhite, RightInk, RightIris, RightGlint, Mouth, Tongue, Cheeks }
		private enum Expression { Idle, Alert, Focus, Dry, Tongue, Dizzy, Adore, Laugh }
		private static readonly Joint[] ExpressionJoints = {
			Joint.Alert, Joint.Focus, Joint.Dry, Joint.Tongue, Joint.Dizzy, Joint.HeartEyes, Joint.Laugh
		};
		private static readonly Color Ink = Color.FromArgb(40,74,116);
		private static readonly Color EyeBlue = Color.FromArgb(127,198,244);
		private static readonly Color Lip = Color.FromArgb(85,49,56);
		private static readonly Color Pink = Color.FromArgb(253,179,179);
		private const float TrackingSocketScale=1.08f;
		private static readonly string[] PartNames = {
			"mask","leftWhite","leftInk","leftIris","leftGlint","rightWhite","rightInk","rightIris","rightGlint","mouth","tongue","cheeks"
		};
		private static readonly PointF[][][] Shapes = LoadShapes();
		private float ovalWeight, leftBlink, rightBlink;
		private static readonly RectangleF LeftSocket=Bounds(Shapes[(int)Expression.Alert][(int)Part.LeftWhite]);
		private static readonly RectangleF RightSocket=Bounds(Shapes[(int)Expression.Alert][(int)Part.RightWhite]);
		internal static readonly PointF EyeCenter=new PointF(
			(LeftSocket.Left+LeftSocket.Right+RightSocket.Left+RightSocket.Right)/4,
			(LeftSocket.Top+LeftSocket.Bottom+RightSocket.Top+RightSocket.Bottom)/4);
		private readonly PointF[][] blended = Array.ConvertAll(Shapes[0], p => new PointF[p.Length]);
		// The traced socket runs clockwise. This arc follows the upper lid between its corners.
		private const int UpperLidStart=38, UpperLidEnd=19;
		private readonly PointF[] upperLid=new PointF[Shapes[0][(int)Part.LeftWhite].Length-UpperLidStart+UpperLidEnd+1];
		internal PointF GlassesCenter { get; private set; }
		private readonly float[] weights = new float[Shapes.Length];

		private static PointF[] ReadPoints(XmlNode node)
		{
			return Array.ConvertAll(node.InnerText.Split(' '), pair => {
				string[] xy=pair.Split(',');
				return new PointF(float.Parse(xy[0],CultureInfo.InvariantCulture),float.Parse(xy[1],CultureInfo.InvariantCulture));
			});
		}

		private static PointF[][][] LoadShapes()
		{
			var doc=new XmlDocument { XmlResolver=null };
			using (var stream=typeof(ChilletFace).Assembly.GetManifestResourceStream("PalGIF.Assets.ChilletFaceContours.xml"))
				doc.Load(stream);
			var all=new PointF[Enum.GetNames(typeof(Expression)).Length][][];
			foreach (XmlElement e in doc.DocumentElement.SelectNodes("expression"))
			{
				var key=(Expression)Enum.Parse(typeof(Expression),e.GetAttribute("name"));
				int extra=key==Expression.Dizzy ? 3 : 0;
				var parts=new PointF[PartNames.Length+extra][];
				for (int i=0;i<PartNames.Length;i++) parts[i]=ReadPoints(e[PartNames[i]]);
				if (key==Expression.Dizzy)
				{
					parts[PartNames.Length]=ReadPoints(e["leftSpiral"]);
					parts[PartNames.Length+1]=ReadPoints(e["rightSpiral"]);
					parts[PartNames.Length+2]=ReadPoints(e["rightSpiralOpening"]);
				}
				if (key!=Expression.Alert) MatchEyeSizes(parts,key==Expression.Dizzy);
				all[(int)key]=parts;
			}
			foreach (Part eye in new[]{Part.LeftWhite,Part.RightWhite})
				BuildOvalEye(all[(int)Expression.Idle],all[(int)Expression.Alert],eye);
			// Framing keeps its own expression but scans with the same eyes as pointer tracking.
			const int firstEye=(int)Part.LeftWhite;
			Array.Copy(all[(int)Expression.Alert],firstEye,all[(int)Expression.Focus],firstEye,
				(int)Part.RightGlint-firstEye+1);
			return all;
		}

		internal void Update(ChilletMotion motion)
		{
			float total=0;
			for (int e=1;e<weights.Length;e++)
			{
				weights[e]=Math.Max(0,motion[ExpressionJoints[e-1]]);
				total+=weights[e];
			}
			weights[0]=Math.Max(0,1-total);
			if (total>1)
				for (int e=1;e<weights.Length;e++) weights[e]/=total;
			for (int i=0;i<blended.Length;i++)
			{
				var dst=blended[i];
				Array.Clear(dst,0,dst.Length);
				for (int e=0;e<weights.Length;e++)
				{
					if (weights[e]<0.00001f) continue;
					float w=weights[e];
					PointF[] src=Shapes[e][i];
					for (int j=0;j<dst.Length;j++)
					{
						dst[j].X+=w*src[j].X;
						dst[j].Y+=w*src[j].Y;
					}
				}
			}

			// Anchor the rigid frames to the sockets before blinking or moving the pupils.
			if (motion[Joint.Glasses] > 0.001f)
			{
				var left = Bounds(blended[(int)Part.LeftWhite]);
				var right = Bounds(blended[(int)Part.RightWhite]);
				GlassesCenter = new PointF((left.Left + left.Right + right.Left + right.Right) / 4,
					(left.Top + left.Bottom + right.Top + right.Bottom) / 4);
			}
			ovalWeight=weights[(int)Expression.Idle]+weights[(int)Expression.Alert]+weights[(int)Expression.Focus];
			// The damped blink joint peaks just below one during a quick blink.
			leftBlink=Math.Min(1,motion[Joint.Blink]/0.86f)*ovalWeight;
			// Hold the wink through natural blinks, including while entering or leaving the pose.
			rightBlink=leftBlink+(1-leftBlink)*weights[(int)Expression.Focus];
			PoseEye(Part.LeftInk,motion,leftBlink);
			PoseEye(Part.RightInk,motion,rightBlink);
		}

		private static RectangleF Bounds(PointF[] outline)
		{
			float minX=outline[0].X,maxX=minX,minY=outline[0].Y,maxY=minY;
			foreach (PointF p in outline)
			{
				minX=Math.Min(minX,p.X); maxX=Math.Max(maxX,p.X);
				minY=Math.Min(minY,p.Y); maxY=Math.Max(maxY,p.Y);
			}
			return RectangleF.FromLTRB(minX,minY,maxX,maxY);
		}

		private static void MatchEyeSizes(PointF[][] parts,bool spiral)
		{
			// Regular expressions have a white socket; the dizzy eyes are drawn only by the spirals.
			RectangleF left=Bounds(parts[spiral ? PartNames.Length : (int)Part.LeftWhite]);
			RectangleF right=Bounds(parts[spiral ? PartNames.Length+1 : (int)Part.RightWhite]);
			float width=(left.Width+right.Width)/2, height=(left.Height+right.Height)/2;
			foreach (Part eye in new[]{Part.LeftWhite,Part.RightWhite})
			{
				bool isLeft=eye==Part.LeftWhite;
				var bounds=isLeft ? left : right;
				float cx=bounds.Left+bounds.Width/2, cy=bounds.Top+bounds.Height/2;
				using (var transform=new Matrix())
				{
					transform.Translate(cx,cy);
					transform.Scale(width/bounds.Width,height/bounds.Height);
					transform.Translate(-cx,-cy);
					for (int i=(int)eye;i<=(int)eye+3;i++) transform.TransformPoints(parts[i]);
					if (spiral)
					{
						transform.TransformPoints(parts[PartNames.Length+(isLeft ? 0 : 1)]);
						if (!isLeft) transform.TransformPoints(parts[PartNames.Length+2]);
					}
				}
			}
		}

		private static void BuildOvalEye(PointF[][] portrait,PointF[][] alert,Part eye)
		{
			int first=(int)eye;
			var bounds=Bounds(portrait[first]);
			float cx=bounds.Left+bounds.Width/2, cy=bounds.Top+bounds.Height/2;
			float rx=bounds.Width*0.46f, ry=bounds.Height*0.5f;
			float inward=eye==Part.LeftWhite ? 1 : -1;
			float pupilX=cx+inward*rx*0.09f;
			float pupilY=cy-ry*0.06f;
			// Use matching landmarks so the socket only scales as the pointer enters or leaves.
			for (int j=0;j<portrait[first].Length;j++)
			{
				double angle=(1.25+2.0*j/portrait[first].Length)*Math.PI;
				float x=(float)Math.Cos(angle)*rx, y=(float)Math.Sin(angle)*ry;
				portrait[first][j]=new PointF(cx+x,cy+y);
				alert[first][j]=new PointF(cx+x*TrackingSocketScale,cy+y*TrackingSocketScale);
				alert[first+1][j]=new PointF(pupilX+x*0.80f,pupilY+y*0.89f);
			}
			// Keep the iris and catchlight from the portrait together inside the moving oval.
			float tracedX=cx+inward*bounds.Width*0.15f;
			for (int layer=first+2;layer<=first+3;layer++)
				for (int j=0;j<alert[layer].Length;j++)
				{
					PointF p=portrait[layer][j];
					alert[layer][j]=new PointF(pupilX+(p.X-tracedX)*0.85f,pupilY+(p.Y-cy)*0.85f);
				}
			// Gaze translates the same pupil, iris and catchlight in both poses.
			for (int layer=first+1;layer<=first+3;layer++) portrait[layer]=alert[layer];
		}

		private void PoseEye(Part ink, ChilletMotion motion, float ovalBlink)
		{
			int index=(int)ink;
			float blink=motion[Joint.Blink];
			var bounds=Bounds(blended[index]);
			float cx=bounds.Left+bounds.Width/2, cy=bounds.Top+bounds.Height/2;
			float width=Math.Max(1,bounds.Width);
			float portraitBlink=blink*(1-ovalWeight);
			var socket=ink==Part.LeftInk ? LeftSocket : RightSocket;
			float puzzled=motion[Joint.Puzzled];
			float eyeX=socket.Left+socket.Width/2, eyeY=socket.Top+socket.Height/2;
			float wink=ink==Part.RightInk ? weights[(int)Expression.Focus] : 0;
			// Undo the head tilt so that a horizontal mouse movement still reads as horizontal.
			double tilt=motion[Joint.Tilt]*Math.PI/180;
			float gx=(float)(motion[Joint.GazeX]*Math.Cos(tilt)+motion[Joint.GazeY]*Math.Sin(tilt));
			float gy=(float)(motion[Joint.GazeY]*Math.Cos(tilt)-motion[Joint.GazeX]*Math.Sin(tilt));
			float inward=ink==Part.LeftInk ? 1 : -1;
			gx+=(inward-gx)*motion[Joint.Convergence];
			float travelX=socket.Width/TrackingSocketScale*0.10f*gx*ovalWeight;
			float travelY=socket.Height/TrackingSocketScale*0.055f*gy*ovalWeight;
			var lid=Shapes[(int)Expression.Tongue][index];
			var lidBounds=Bounds(lid);
			float lidX=lidBounds.Left+lidBounds.Width/2, lidY=lidBounds.Top+lidBounds.Height/2;
			for (int layer=index-1;layer<=index+2;layer++)
			{
				PointF[] pts=blended[layer];
				for (int j=0;j<pts.Length;j++)
				{
					float x=pts[j].X,y=pts[j].Y;
					if (layer>=index)
					{
						x+=travelX;
						y+=travelY;
					}
					float inside=Math.Max(0,1-Math.Abs(x-cx)*2/width)*(1-ovalWeight);
					x+=motion[Joint.GazeX]*2.6f*inside;
					y+=motion[Joint.GazeY]*1.3f*inside;
					float closedX=cx, closedY=cy;
					if (layer<=index)
					{
						closedX+=(lid[j].X-lidX)*width/lidBounds.Width;
						closedY+=lid[j].Y-lidY;
					}
					float posedY=y+(closedY-y)*portraitBlink;
					if (layer==index-1)
					{
						// Close the opening over the eye; the iris and catchlight stay at their gaze position.
						float u=2*(x-socket.Left)/socket.Width-1;
						float creaseY=socket.Top+socket.Height*(0.58f+(0.07f-0.14f*wink)*(1-u*u));
						posedY+=(creaseY-y)*ovalBlink;
					}
					float posedX=x+(closedX-x)*portraitBlink;
					pts[j]=new PointF(posedX+(posedX-eyeX)*0.12f*puzzled,posedY+(posedY-eyeY)*0.05f*puzzled);
				}
			}
		}

		internal void FillCap(Graphics g, Color color, Func<PointF,PointF> deform)
		{
			var edge=Array.ConvertAll(blended[(int)Part.Mask],p=>deform(p));
			using (var path=new GraphicsPath())
			using (var brush=new SolidBrush(color))
			{
				path.AddCurve(edge,0.35f);
				path.AddLine(edge[edge.Length-1],deform(new PointF(198,64)));
				path.AddLine(deform(new PointF(198,64)),deform(new PointF(72,64)));
				path.CloseFigure();
				g.FillPath(brush,path);
			}
		}

		private static Color MixColor(Color a,Color b,float w) => Color.FromArgb(
			(int)(a.R+(b.R-a.R)*w),(int)(a.G+(b.G-a.G)*w),(int)(a.B+(b.B-a.B)*w));

		private static void Fill(Graphics g,PointF[] points,Color color)
		{
			using (var brush=new SolidBrush(color)) g.FillPolygon(brush,points);
		}

		private void DrawEye(Graphics g,Part first,float adore,float dizzy,float ovalBlink)
		{
			int i=(int)first;
			Fill(g,blended[i],Color.White);
			GraphicsState eyeState=null;
			if (ovalWeight>0.001f)
			{
				eyeState=g.Save();
				using (var socket=new GraphicsPath())
				{
					socket.AddPolygon(blended[i]);
					g.SetClip(socket,CombineMode.Intersect);
				}
			}
			Fill(g,blended[i+1],MixColor(Ink,Color.FromArgb(146,30,70),adore));
			Fill(g,blended[i+2],MixColor(EyeBlue,Color.FromArgb(255,146,183),adore));
			Fill(g,blended[i+3],Color.White);
			if (eyeState!=null)
			{
				// The upper lash follows the socket as it blinks, independently of the pupil.
				var rim=blended[i];
				for (int j=0;j<upperLid.Length;j++)
					upperLid[j]=rim[(UpperLidStart+j)%rim.Length];
				using (var lash=new Pen(Ink,4f*ovalWeight) { LineJoin=LineJoin.Round })
					g.DrawLines(lash,upperLid);
				g.Restore(eyeState);
				// The lid remains visible even once the opening has closed completely.
				if (ovalBlink>0.001f)
					using (var crease=new Pen(Ink,(first==Part.RightWhite ? 2.1f+weights[(int)Expression.Focus] : 2.1f)*ovalBlink)
						{ StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round })
						g.DrawLines(crease,upperLid);
			}
			if (dizzy>0.002f)
			{
				var spiral=Shapes[(int)Expression.Dizzy][PartNames.Length+(first==Part.LeftWhite ? 0 : 1)];
				var state=g.Save();
				var center=Shapes[(int)Expression.Dizzy][i+1][0];
				g.TranslateTransform(center.X,center.Y);
				g.ScaleTransform(dizzy,dizzy);
				g.TranslateTransform(-center.X,-center.Y);
				using (var lines=new GraphicsPath(FillMode.Alternate))
				using (var brush=new SolidBrush(Color.FromArgb((int)(255*dizzy),37,62,81)))
				{
					lines.AddPolygon(spiral);
					if (first==Part.RightWhite) lines.AddPolygon(Shapes[(int)Expression.Dizzy][PartNames.Length+2]);
					g.FillPath(brush,lines);
				}
				g.Restore(state);
			}
		}

		internal void Draw(Graphics g,ChilletMotion motion)
		{
			float adore=Math.Min(1,motion[Joint.HeartEyes]), dizzy=Math.Min(1,motion[Joint.Dizzy]);
			DrawEye(g,Part.LeftWhite,adore,dizzy,leftBlink);
			DrawEye(g,Part.RightWhite,adore,dizzy,rightBlink);
			var mouthState=g.Save();
			var mouth=Bounds(blended[(int)Part.Mouth]);
			float x=mouth.Left+mouth.Width/2, y=mouth.Top;
			float puzzled=motion[Joint.Puzzled];
			float open=motion[Joint.OpenMouth];
			g.TranslateTransform(x,y);
			float widthScale=1-0.8f*Math.Min(1,open*4);
			g.ScaleTransform((1+0.45f*puzzled)*widthScale,1+motion[Joint.Jaw]+0.24f*puzzled);
			g.TranslateTransform(-x,-y);
			float smile = motion[Joint.Glasses] * (weights[(int)Expression.Idle] + weights[(int)Expression.Alert])
				* (1 - puzzled);
			Color mouthColor = MixColor(Lip, Ink, weights[(int)Expression.Idle]);
			Fill(g, blended[(int)Part.Mouth], Color.FromArgb((int)(255 * Math.Max(0, 1 - smile)), mouthColor));
			if (smile > 0.001f)
			{
				using (var line = new Pen(Color.FromArgb((int)(255 * Math.Min(1, smile)), Ink), 2.3f)
					{ StartCap = LineCap.Round, EndCap = LineCap.Round })
					g.DrawBezier(line, x - 5, y, x - 3, y + 5, x + 3, y + 5, x + 6, y - 0.5f);
			}
			Fill(g,blended[(int)Part.Tongue],Pink);
			g.Restore(mouthState);
			if (open>0.02f)
			{
				float width=6+11*open, height=3+16*open;
				using (var lip=new SolidBrush(Ink))
				using (var tongue=new SolidBrush(Pink))
				{
					g.FillEllipse(lip,x-width/2,y+2-height/2,width,height);
					g.FillEllipse(tongue,x-5*open,y+2+open,10*open,6*open);
				}
			}
			var cheeks=blended[(int)Part.Cheeks];
			using (var hatch=new Pen(MixColor(Color.FromArgb(255,209,207),Pink,motion[Joint.Blush]),2.15f)
				{StartCap=LineCap.Round,EndCap=LineCap.Round})
				for (int i=0;i<cheeks.Length;i+=2) g.DrawLine(hatch,cheeks[i],cheeks[i+1]);
		}
	}
}
