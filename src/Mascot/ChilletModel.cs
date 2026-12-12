using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PalGIF.Mascot
{
	internal sealed class ChilletModel
	{
		private static readonly Color Ink = Color.FromArgb(56, 85, 109);
		private static readonly Color Blue = Color.FromArgb(151, 209, 252);
		private static readonly Color Navy = Color.FromArgb(43, 71, 117);
		private static readonly Color Snow = Color.FromArgb(255, 254, 252);
		private static readonly Color Coral = Color.FromArgb(255, 150, 167);
		private readonly ChilletFace face = new ChilletFace();
		private readonly ChilletMotion motion;
		internal ChilletModel(ChilletMotion motion) { this.motion = motion; }
		private float V(Joint joint) => motion[joint];

		// Cubic control points in the same coordinate system for every expression.
		private static PointF[] Points(params float[] xy)
		{
			var result = new PointF[xy.Length/2];
			for (int i=0;i<result.Length;i++) result[i]=new PointF(xy[2*i],xy[2*i+1]);
			return result;
		}

		// Jaw, neck and chest share a contour so a head tilt cannot open a seam.
		private const float ChestBase = 280;
		private PointF RightShoulder
		{
			get
			{
				float inset=V(Joint.RightShoulderInset);
				return new PointF(158-inset,222-0.5f*inset);
			}
		}
		// Trace from one lower side to the other. The fill implicitly closes the base;
		// the ink follows only the visible silhouette.
		private static readonly PointF[] Bust = Points(
			68,282, 68,276,70,268,72,263, 87,234,97,200,103,169,
			101,168,98,166,97,163, 93,171,84,180,77,178,
			70,177,69,166,76,157, 68,156,60,148,61,140, 61,133,69,131,80,135,
			74,114,89,84,119,77, 154,66,189,88,195,119,
			196,123,195,128,193,132, 199,127,208,126,212,131,
			217,138,211,147,201,150, 207,157,209,168,203,170,
			195,173,184,167,180,157, 175,161,171,164,167,166,
			164,186,160,212,156,233, 148,248,142,266,141,282);
		private static readonly PointF[] SideStripe = Points(
			102,168, 106,170,109,169,111,169, 108,178,104,209,95,236,
			87,248,75,264,71,282, 67,282,66,271,71,257, 84,222,95,192,102,168);
		// The inner arcs extend behind the crown even when the ears swivel outwards.
		private static readonly PointF[] LeftEar = Points(
			-21,22, -41,22,-56,8,-60,-10, -63,-23,-61,-36,-57,-43,
			-55,-45,-49,-46,-45,-47, -16,-53,13,-43,22,-24,
			28,-11,30,4,22,14, 14,24,-6,22,-21,22);
		private static readonly PointF[] LeftEarCap = Points(
			-64,-13, -64,-23,-62,-39,-57,-46, -47,-50,-35,-50,-27,-48,
			-33,-46,-39,-42,-42,-38, -43,-32,-41,-26,-43,-21, -48,-20,-53,-21,-56,-19,
			-58,-16,-59,-11,-58,-5, -61,-7,-63,-10,-64,-13);
		private static readonly PointF[] RightEar = Points(
			-14,-17, -7,-34,11,-43,28,-44, 42,-46,57,-44,65,-39,
			67,-35,67,-21,64,-9, 59,9,42,22,20,23,
			6,24,-11,22,-17,12, -22,3,-18,-7,-14,-17);
		private static readonly PointF[] RightEarCap = Points(
			32,-46, 44,-50,58,-45,67,-41, 72,-32,70,-15,61,-4,
			61,-10,60,-13,59,-15, 56,-17,49,-18,47,-20,
			47,-25,50,-31,48,-36, 44,-40,38,-43,32,-46);
		// Keep the inner edge behind the chest throughout the tail swing.
		private static readonly PointF[] Tail = Points(
			124,282, 124,264,125,245,141,232, 157,219,179,212,198,220,
			189,228,184,239,183,253, 182,264,181.5f,274,181,282);
		// The open ends blend into the chest; only the sides and tip are inked.
		private static readonly PointF[] LeftPaw = Points(
			-8,6, -11,12,-13,21,-12,27, -12,33,-9,38,-5,38,
			0,39,5,36,6,32, 8,25,9,18,9.5f,13);
		private static readonly PointF[] LeftWrist = Points(
			9.5f,13, 11,6,11,1,7,-1, 2,-6,-3,-3,-8,6);
		// The open ends of a lifted paw sit on its moving attachment point.
		private static readonly PointF[] RaisedPaw = Points(
			-10,0, -11,6,-11,13,-10,20, -9,26,-6,30,0,30,
			6,30,9,26,10,20, 11,13,11,6,10,0);
		private static readonly PointF[] RaisedWrist = Points(
			10,0, 9,-4,6,-6,0,-6, -6,-6,-9,-4,-10,0);
		private static readonly PointF[] RightPaw = Points(
			-10,8, -12,13,-14,21,-14,26, -14,33,-11,37,-7,36,
			-1,36,4,29,7,22, 9,17,10,12,10,7);
		private static readonly PointF[] RightWrist = Points(
			10,7, 11,1,8,-3,2,-3, -3,-4,-7,0,-10,8);
		private static readonly PointF[] Heart = Points(
			0,8, -3,5,-12,0,-11,-5, -10,-11,-3,-11,0,-5,
			4,-12,12,-10,12,-4, 12,0,5,6,0,8);

		private static float Clamp(float x) => Math.Max(0,Math.Min(1,x));
		private static float Mix(float a,float b,float t) => a+(b-a)*t;

		private static GraphicsPath Curve(PointF[] points, Func<PointF,PointF> deform=null)
		{
			var path=new GraphicsPath();
			path.AddBeziers(deform == null ? points : Array.ConvertAll(points,p=>deform(p)));
			path.CloseFigure();
			return path;
		}

		private static void Paint(Graphics g, GraphicsPath shape, Color color, Pen line=null)
		{
			using (var fill=new SolidBrush(color)) g.FillPath(fill,shape);
			if (line!=null) g.DrawPath(line,shape);
		}

		private static void Patch(Graphics g,PointF[] pts,Color color,Pen line=null,Func<PointF,PointF> deform=null)
		{
			using (var shape=Curve(pts,deform)) Paint(g,shape,color,line);
		}

		private static void Ellipse(Graphics g, Color color,float x,float y,float w,float h)
		{
			using (var brush=new SolidBrush(color)) g.FillEllipse(brush,x,y,w,h);
		}

		private static Pen Stroke(Color color,float width) => new Pen(color,width)
			{StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};

		private static PointF Rotate(PointF p,float x,float y,float angle)
		{
			double a=angle*Math.PI/180, c=Math.Cos(a), s=Math.Sin(a);
			return new PointF(x+(float)((p.X-x)*c-(p.Y-y)*s),y+(float)((p.X-x)*s+(p.Y-y)*c));
		}

		private PointF HeadOffset => new PointF(V(Joint.Turn)-10*V(Joint.Curl),
			14*V(Joint.Curl)-V(Joint.Reach)-0.45f*V(Joint.Lift));

		private PointF Spine(PointF p)
		{
			float w=Clamp((ChestBase-p.Y)/(ChestBase-182));
			w=w*w*(3-2*w);
			PointF head=Rotate(p,135,154,V(Joint.Tilt));
			PointF offset=HeadOffset;
			return new PointF(Mix(p.X,head.X+offset.X,w),Mix(p.Y,head.Y+offset.Y,w));
		}

		private PointF TailBone(PointF p)
		{
			float w=Clamp((ChestBase-p.Y)/60);
			return Rotate(p,152,ChestBase,(V(Joint.TailBase)*0.25f+V(Joint.TailTip)*w*0.38f)*w);
		}

		private static PointF Blend(PointF from,PointF to,float amount) =>
			new PointF(Mix(from.X,to.X,amount),Mix(from.Y,to.Y,amount));

		private Matrix BodyTransform(Size size)
		{
			float scale=Math.Min(size.Width/280f,size.Height/294f);
			float stretch=V(Joint.Stretch);
			var matrix=new Matrix();
			matrix.Translate(size.Width/2-150*scale,size.Height/2-147*scale);
			matrix.Scale(scale,scale);
			matrix.Translate(135+V(Joint.Sway)*0.6f,ChestBase);
			matrix.Scale(1-stretch*0.32f,1+stretch*0.65f);
			matrix.Translate(-135,-ChestBase);
			return matrix;
		}

		internal PointF EyeCenter(Size size)
		{
			// Midpoint of the alert eye sockets in face coordinates.
			PointF center=ChilletFace.EyeCenter;
			center.X+=V(Joint.Turn)*0.33f;
			var points=new[]{Spine(center)};
			using (var transform=BodyTransform(size)) transform.TransformPoints(points);
			return points[0];
		}

		public void Draw(Graphics g,Size size)
		{
			if (size.Width<=0 || size.Height<=0) return;
			face.Update(motion);
			var outer=g.Save();
			g.SmoothingMode=SmoothingMode.AntiAlias;
			using (var transform=BodyTransform(size)) g.MultiplyTransform(transform);
			using (var ink=Stroke(Ink,2.05f))
			using (var bust=new GraphicsPath())
			using (var tail=new GraphicsPath())
			{
				var body=Array.ConvertAll(Bust,Spine);
				bust.AddBeziers(body);
				// Fill to the same lower crop as the torso, leaving the root open.
				tail.AddBeziers(Array.ConvertAll(Tail, TailBone));
				ink.StartCap=LineCap.Flat;
				Paint(g,tail,Blue,ink);
				ink.StartCap=LineCap.Round;
				DrawEar(g,99,100,6+V(Joint.LeftEar),LeftEar,LeftEarCap,ink);
				DrawEar(g,174,97,4-V(Joint.RightEar),RightEar,RightEarCap,ink);
				DrawBust(g,ink,bust);
				DrawFace(g);
				// Anchor the paws to the chest without reshaping the torso to fit the viewfinder.
				float finder=Clamp(V(Joint.Finder));
				var chest=Spine(new PointF(137,205));
				// Compensate for the wrist rotating over its pivot so the root rises with the tip.
				chest.Y+=10*finder*(1-finder);
				const float pawOffset=22;
				var left=Blend(Spine(new PointF(110,210)),new PointF(chest.X-pawOffset,chest.Y),finder);
				var right=Blend(Spine(RightShoulder),new PointF(chest.X+pawOffset,chest.Y),finder);
				float keyboard=Clamp(V(Joint.Keyboard));
				if (keyboard>0.01f)
				{
					float tap=V(Joint.Typing);
					DrawKeyboard(g,keyboard,tap);
					left=Blend(left,new PointF(108,211+14*tap),keyboard);
					right=Blend(right,TypingShoulder(body,tap),keyboard);
				}
				DrawPaw(g,left,PosePaw(LeftPaw,RaisedPaw,finder),PosePaw(LeftWrist,RaisedWrist,finder),
					V(Joint.LeftPaw),V(Joint.LeftReach),ink,bust);
				DrawRightPaw(g,right,ink,bust,finder);
				// Reveal the viewfinder above the paws as they finish rising.
				const float revealAt=0.85f;
				if (finder>revealAt) DrawFinder(g,Spine(new PointF(129,170)),(finder-revealAt)/(1-revealAt));
				DrawProps(g);
			}
			g.Restore(outer);
		}

		private void DrawBust(Graphics g,Pen ink,GraphicsPath bust)
		{
			var clip=g.Save(); g.SetClip(bust,CombineMode.Intersect);
			using (var fur=new SolidBrush(Snow)) g.FillRectangle(fur,bust.GetBounds());
			Patch(g,SideStripe,Blue,null,Spine);
			face.FillCap(g,Blue,Spine);
			g.Restore(clip);
			g.DrawPath(ink,bust);
			Patch(g,Points(130,236,133,243,126,260,111,274,106,267,112,249,130,236),Navy,null,Spine);
			Patch(g,Points(97,250,103,253,105,265,100,273,92,270,90,259,97,250),Navy,null,Spine);
			Patch(g,Points(143,252,142,261,132,271,122,275,123,268,132,256,143,252),Navy,null,Spine);
		}

		private Matrix HeadTransform()
		{
			PointF offset=HeadOffset;
			var matrix=new Matrix();
			matrix.Translate(135+offset.X,154+offset.Y);
			matrix.Rotate(V(Joint.Tilt)); matrix.Translate(-135,-154);
			return matrix;
		}

		private void DrawFace(Graphics g)
		{
			var h=g.Save();
			using (var head=HeadTransform()) g.MultiplyTransform(head);
			float look=V(Joint.Turn)*0.33f;
			g.TranslateTransform(look,0);
			face.Draw(g,motion);
			if (V(Joint.Glasses) > 0.001f) DrawGlasses(g);
			g.Restore(h);
		}

		// Coordinates are relative to the midpoint of the eye sockets, in the head's local space.
		private static readonly PointF[] Lens = Points(
			-22,-9, -22,-17,-18,-22,-10,-22, -4,-23,7,-23,13,-22,
			21,-21,23,-16,23,-8, 23,0,22,10,20,14,
			17,21,10,23,1,23, -9,23,-16,22,-20,16, -24,10,-23,-1,-22,-9);
		private static readonly Color FrameColor = Color.FromArgb(35, 62, 99);
		private static readonly Color LightStrip = Color.FromArgb(91, 232, 244);

		private PointF GlassesCenter => new PointF(face.GlassesCenter.X,
			face.GlassesCenter.Y + 5 * (1 - V(Joint.Glasses)));

		private void DrawGlasses(Graphics g)
		{
			float opacity = Clamp(V(Joint.Glasses));
			int alpha = (int)(255 * opacity);
			var center = GlassesCenter;
			g.TranslateTransform(center.X, center.Y);
			using (var frame = Stroke(Color.FromArgb(alpha, FrameColor), 4.8f))
			using (var temple = Stroke(Color.FromArgb(alpha, FrameColor), 6))
			using (var light = Stroke(Color.FromArgb(alpha, LightStrip), 2.2f))
			using (var lens = Curve(Lens))
			{
				g.DrawLine(temple, -54, -6, -59, -8);
				g.DrawLine(temple, 54, -6, 64, -8);
				g.DrawLine(light, 56, -6.5f, 62, -7.7f);
				g.DrawBezier(frame, -10, -1, -6, -7, 4, -7, 10, -1);
				foreach (int offset in LensOffsets)
				{
					var state = g.Save();
					g.TranslateTransform(offset, 0);
					g.DrawPath(frame, lens);
					g.Restore(state);
				}
			}

			float glint = motion.LensGlint * opacity;
			if (glint <= 0.01f) return;
			g.TranslateTransform(50, -20);
			g.ScaleTransform(glint, glint);
			using (var star = new GraphicsPath())
			using (var line = Stroke(LightStrip, 1.4f))
			{
				star.AddPolygon(GlintPoints);
				Paint(g, star, Color.White, line);
			}
		}

		private static readonly int[] LensOffsets = { -32, 32 };
		private static readonly PointF[] GlintPoints = Points(0,-10, 2,-3, 8,0, 2,2, 0,9, -2,2, -8,0, -2,-2);

		private PointF TypingShoulder(PointF[] body,float tap)
		{
			// Slide the outer end of the paw along the chest's penultimate Bezier.
			int i=body.Length-7;
			float t=0.65f-0.22f*tap;
			var a=Blend(body[i],body[i+1],t);
			var b=Blend(body[i+1],body[i+2],t);
			var c=Blend(body[i+2],body[i+3],t);
			var edge=Blend(Blend(a,b,t),Blend(b,c,t),t);
			var wrist=Rotate(RightPaw[RightPaw.Length-1],0,0,V(Joint.RightPaw));
			float reach=Clamp(V(Joint.RightReach));
			return new PointF(edge.X-wrist.X*reach,edge.Y-wrist.Y*reach);
		}

		private void DrawRightPaw(Graphics g, PointF shoulder, Pen ink, GraphicsPath bust, float finder)
		{
			float angle = V(Joint.RightPaw), reach = V(Joint.RightReach);
			// Give the framing pose priority if the glasses gesture is still in progress.
			float push = Clamp(V(Joint.PushGlasses)) * (1-finder);
			if (push > 0.001f)
			{
				// Keep the gesture on the upper chest, below the cheek.
				var raisedShoulder = Spine(new PointF(149, 196));
				shoulder.X = Mix(shoulder.X, raisedShoulder.X, push);
				shoulder.Y = Mix(shoulder.Y, raisedShoulder.Y, push);
				angle = Mix(angle, -138 + 0.5f * V(Joint.Tilt), push);
				reach = Mix(reach, 1, push);
			}
			// At the keyboard the chest already supplies the outline above the paw.
			var wrist=V(Joint.Keyboard)>0.99f && push<0.001f ? null : PosePaw(RightWrist,RaisedWrist,finder);
			DrawPaw(g,shoulder,PosePaw(RightPaw,RaisedPaw,finder),wrist,angle,reach,ink,bust);
		}

		private void DrawEar(Graphics g,float x,float y,float angle,PointF[] shape,PointF[] cap,Pen ink)
		{
			using (var transform=HeadTransform())
			using (var ear=Curve(shape))
			using (var tip=Curve(cap))
			{
				transform.Translate(x,y);
				transform.Rotate(angle);
				ear.Transform(transform);
				tip.Transform(transform);
				Paint(g,ear,Blue);
				var clip=g.Save(); g.SetClip(ear,CombineMode.Intersect);
				Paint(g,tip,Navy);
				g.Restore(clip); g.DrawPath(ink,ear);
			}
		}

		private static PointF[] PosePaw(PointF[] rest,PointF[] raised,float amount)
		{
			if (amount<0.001f) return rest;
			if (amount>0.999f) return raised;
			// Shorten the forearm at mid-lift without scaling the outline stroke.
			float swing=4*amount*(1-amount);
			float length=1-0.5f*swing*swing;
			var points=new PointF[rest.Length];
			for (int i=0;i<points.Length;i++)
			{
				points[i]=Blend(rest[i],raised[i],amount);
				points[i].Y*=length;
			}
			return points;
		}

		private void DrawPaw(Graphics g,PointF shoulder,PointF[] outline,PointF[] wrist,float angle,float reach,Pen ink,GraphicsPath bust)
		{
			reach=Clamp(reach);
			if (reach<0.01f) return;
			using (var transform=new Matrix())
			using (var paw=new GraphicsPath())
			using (var root=wrist==null ? null : new GraphicsPath())
			{
				transform.Translate(shoulder.X,shoulder.Y);
				transform.Rotate(angle);
				transform.Scale(reach,reach);
				var s=g.Save();
				g.MultiplyTransform(transform);
				paw.AddBeziers(outline);
				if (root==null)
				{
					Paint(g,paw,Snow,ink);
					g.Restore(s);
					return;
				}
				root.AddBeziers(wrist);
				using (var fill=(GraphicsPath)paw.Clone())
				{
					fill.AddPath(root,true);
					Paint(g,fill,Snow);
				}
				g.DrawPath(ink,paw);
				g.Restore(s);

				// Ink the wrist only where it forms the outer silhouette.
				s=g.Save();
				g.SetClip(bust,CombineMode.Exclude);
				g.MultiplyTransform(transform);
				g.DrawPath(ink,root);
				g.Restore(s);
			}
		}

		private static void DrawHeart(Graphics g,float x,float y,float scale,Color color)
		{
			var s=g.Save(); g.TranslateTransform(x,y); g.ScaleTransform(scale,scale);
			Patch(g,Heart,color); g.Restore(s);
		}

		private static readonly Color Ice=Color.FromArgb(0,210,243);

		private void DrawFinder(Graphics g,PointF center,float finder)
		{
			var state=g.Save();
			g.TranslateTransform(center.X,center.Y);
			float scale=0.56f*finder;
			g.ScaleTransform(scale,scale);
			// Keep the bottom corners on the paw tips as the frame grows upward.
			const int halfWidth=55, halfHeight=32, bottom=23;
			g.TranslateTransform(0,bottom-halfHeight);
			var color=Color.FromArgb((int)(255*finder),Ice);
			using (var dots=new Pen(color,2.4f) { DashStyle=DashStyle.Dot, DashCap=DashCap.Round })
			using (var glow=new Pen(Color.FromArgb((int)(42*finder),Ice),9))
			using (var corner=new Pen(color,6))
			using (var marks=new GraphicsPath())
			{
				g.DrawRectangle(dots,-halfWidth,-halfHeight,2*halfWidth,2*halfHeight);
				for (int i=0;i<4;i++)
				{
					int dx=i%2==0?-1:1, dy=i<2?-1:1;
					marks.StartFigure();
					marks.AddLine((halfWidth-13)*dx,halfHeight*dy,halfWidth*dx,halfHeight*dy);
					marks.AddLine(halfWidth*dx,halfHeight*dy,halfWidth*dx,(halfHeight-10)*dy);
				}
				g.DrawPath(glow,marks);
				g.DrawPath(corner,marks);
			}
			float pulse=(float)Math.Sin(motion.Time*4);
			DrawSpark(g,0,0,1+0.09f*pulse,color);
			DrawSpark(g,-94,29,0.88f+0.17f*pulse,color);
			DrawSpark(g,94,68,0.9f-0.17f*pulse,color);
			g.Restore(state);
		}

		private static void DrawSpark(Graphics g,float x,float y,float scale,Color color)
		{
			var state=g.Save();
			g.TranslateTransform(x,y);
			g.ScaleTransform(scale,scale);
			using (var brush=new SolidBrush(color)) g.FillPolygon(brush,GlintPoints);
			g.Restore(state);
		}

		private static readonly PointF[] QuestionHook=Points(
			-22,-17, -15,-38,20,-38,21,-15, 22,4,0,4,0,20);

		private void DrawQuestion(Graphics g,float scale)
		{
			var state=g.Save();
			float bob=(float)Math.Sin(motion.Time*3.2);
			g.TranslateTransform(246,101+HeadOffset.Y+3*bob);
			g.RotateTransform(6+3*bob);
			g.ScaleTransform(scale,scale);
			using (var border=Stroke(Ink,13))
			using (var fill=Stroke(Snow,8))
			{
				g.DrawBeziers(border,QuestionHook);
				g.DrawBeziers(fill,QuestionHook);
			}
			Ellipse(g,Ink,-7,30,14,14);
			Ellipse(g,Snow,-4.5f,32.5f,9,9);
			g.Restore(state);
		}

		private static readonly PointF[] Keyboard = Points(
			-53,-16, -51,-20,-49,-20,-44,-20,  -14,-20,14,-20,44,-20,
			49,-20,51,-20,53,-16,  56,-9,60,0,63,9,  64,14,61,16,56,16,
			20,16,-20,16,-56,16,  -61,16,-64,14,-63,9,  -60,0,-56,-9,-53,-16);

		private static void DrawKeyboard(Graphics g,float amount,float tap)
		{
			var state=g.Save();
			g.TranslateTransform(130,262+48*(1-amount));
			using (var edge=Stroke(Ink,3))
			{
				g.TranslateTransform(0,5);
				Patch(g,Keyboard,Ink,edge);
				g.TranslateTransform(0,-5);
				Patch(g,Keyboard,Blue,edge);
			}
			using (var key=Stroke(Snow,5))
			{
				for (int row=0;row<3;row++)
					for (int col=-3;col<=3;col++)
					{
						// The mascot faces us, so the space bar goes on the far row.
						if (row==0 && Math.Abs(col)==1) continue;
						float halfWidth=row==0 && col==0 ? 16 : 3;
						float x=col*(14+row*0.9f), y=row*10-12;
						bool down=row==1 && ((col==-2 && tap>0.35f) || (col==1 && tap< -0.35f));
						key.Color=down ? Ice : Snow;
						g.DrawLine(key,x-halfWidth,y,x+halfWidth,y);
					}
			}
			g.Restore(state);
		}

		private static readonly PointF[] Drop=Points(0,-14,-2,-8,-9,0,-9,5,
			-9,17,9,17,9,5,9,0,2,-8,0,-14);

		private void DrawSweat(Graphics g,float amount)
		{
			var state=g.Save();
			using (var head=HeadTransform()) g.MultiplyTransform(head);
			g.TranslateTransform(199,98+16*motion.SweatSlide);
			g.ScaleTransform(amount,amount);
			using (var pen=Stroke(Ink,2.4f)) Patch(g,Drop,Ice,pen);
			Ellipse(g,Snow,-6,1,4,7);
			g.Restore(state);
		}

		private static readonly PointF[] SleepLetter = Points(-8,-8,8,-8,-8,8,8,8);

		private void DrawSleepLetters(Graphics g,float amount)
		{
			for (int i=0;i<3;i++)
			{
				double phase=(motion.Time/3.2+i/3d)%1;
				float opacity=amount*(float)Math.Sin(phase*Math.PI);
				var state=g.Save();
				g.TranslateTransform(217+(float)phase*40,124-(float)phase*90);
				g.RotateTransform(-10+8*(float)Math.Sin(phase*6.28));
				float scale=0.45f+(float)phase;
				g.ScaleTransform(scale,scale);
				using (var outline=Stroke(Color.FromArgb((int)(255*opacity),Snow),8))
				using (var line=Stroke(Color.FromArgb((int)(255*opacity),Navy),4))
				{
					g.DrawLines(outline,SleepLetter);
					g.DrawLines(line,SleepLetter);
				}
				g.Restore(state);
			}
		}

		private static void DrawSurprise(Graphics g,float amount)
		{
			var state=g.Save();
			g.TranslateTransform(223,99);
			g.ScaleTransform(amount,amount);
			using (var edge=Stroke(Ink,10))
			using (var flash=Stroke(Color.FromArgb(255,209,80),6))
			{
				for (int i=0;i<3;i++)
				{
					g.RotateTransform(i==0 ? -38 : 31);
					int end=i==1 ? 44 : 34;
					g.DrawLine(edge,16,0,end,0);
					g.DrawLine(flash,16,0,end,0);
				}
			}
			g.Restore(state);
		}

		private void DrawProps(Graphics g)
		{
			if (V(Joint.Sweat)>0.02f) DrawSweat(g,V(Joint.Sweat));
			if (V(Joint.Snooze)>0.01f) DrawSleepLetters(g,Clamp(V(Joint.Snooze)));
			if (V(Joint.Surprise)>0.01f) DrawSurprise(g,V(Joint.Surprise));
			float question=V(Joint.Question);
			if (question>0.01f) DrawQuestion(g,question);
			float camera=Clamp(V(Joint.Camera)), hearts=Clamp(V(Joint.Hearts));
			if (camera>0.01f)
			{
				var s=g.Save(); g.TranslateTransform(205,ChestBase); g.ScaleTransform(camera,camera);
				using (var stand=Stroke(Ink,4))
				{
					g.DrawLine(stand,0,-31,-12,0); g.DrawLine(stand,0,-31,1,0); g.DrawLine(stand,0,-31,14,0);
				}
				Patch(g,Points(-19,-55,-19,-59,-14,-59,-11,-59, 0,-59,9,-59,15,-59,
					20,-59,20,-55,20,-51, 20,-45,20,-39,20,-35, 20,-30,15,-30,11,-30,
					0,-30,-9,-30,-15,-30, -19,-30,-19,-34,-19,-38, -19,-45,-19,-51,-19,-55),Ink);
				Patch(g,Points(18,-50,22,-52,29,-57,32,-57,33,-53,33,-38,32,-34,
					28,-34,22,-39,18,-41,17,-44,17,-47,18,-50),Ink);
				for(int i=0;i<2;i++)
				{
					float x=-18+i*20;
					Ellipse(g,Ink,x,-76,20,20); Ellipse(g,Snow,x+7,-69,6,6);
				}
				using (var light=new SolidBrush(Snow)) g.FillPolygon(light,Points(-5,-51,-5,-38,6,-44));
				g.Restore(s);
			}
			if (hearts>0.01f)
				for (int i=0;i<3;i++)
				{
					double phase=(motion.Time*0.82+i/3d)%1;
					float pulse=(float)Math.Sin(phase*Math.PI);
					float x=114+i*17+7*(float)Math.Sin(phase*Math.PI*1.3);
					DrawHeart(g,x,79+HeadOffset.Y-(float)phase*42,hearts*pulse*(0.61f+0.12f*i),
						Color.FromArgb((int)(225*hearts*pulse),Coral));
				}
		}
	}
}
