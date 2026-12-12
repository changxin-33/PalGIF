using System;
using System.Drawing;

namespace PalGIF.Mascot
{
	internal enum ChilletPose { Idle, Curious, Playing, Framing, Filming, Celebrating, Puzzled, Converting, Sleeping, Waking }
	internal enum Joint
	{
		Sway, Stretch, Lift, Curl, Reach, Turn, Tilt, LeftEar, RightEar, TailBase, TailTip,
		LeftPaw, RightPaw, LeftReach, RightReach, RightShoulderInset, Blink, Alert, Focus, Dry, HeartEyes, Dizzy, Laugh,
		GazeX, GazeY, Tongue, Jaw, Blush, Camera, Finder, Hearts, Convergence, Glasses, PushGlasses,
		Puzzled, Question, Keyboard, Typing, Sweat, OpenMouth, Snooze, Surprise, Count
	}

	internal sealed class ChilletMotion
	{
		private readonly float[] value = new float[(int)Joint.Count];
		private readonly float[] speed = new float[(int)Joint.Count];
		private readonly float[] target = new float[(int)Joint.Count];
		private double age, time;
		private bool greeting;
		internal float SweatSlide { get; private set; }
		private float framingReach;
		private bool aiEnabled;
		private double glassesStart;
		private float initialPawLift;
		private const double PawAtTop = 0.36, GlassesReveal = PawAtTop + 0.08;
		private const double PawLowering = GlassesReveal + 0.28, PawAtRest = PawLowering + 0.44;
		private double GlassesAge => time - glassesStart;
		internal float LensGlint => aiEnabled ? Beat(GlassesAge, GlassesReveal + 0.09, PawLowering + 0.08) : 0;

		internal void SetAiEnabled(bool enabled)
		{
			if (aiEnabled == enabled) return;
			aiEnabled = enabled;
			glassesStart = time;
			if (enabled)
			{
				initialPawLift = this[Joint.PushGlasses];
				value[(int)Joint.Glasses] = speed[(int)Joint.Glasses] = 0;
			}
		}

		private int playVariant = -1;

		public ChilletPose Pose { get; private set; }
		public PointF Look { get; set; }
		public float this[Joint joint] => value[(int)joint];
		public double Time => time;

		public ChilletMotion()
		{
			Evaluate();
			Array.Copy(target, value, value.Length);
		}

		internal void Greet() => greeting = true;

		public void SetPose(ChilletPose pose)
		{
			// Keep the forward lean when lifting the paws from pointer tracking.
			if (pose == ChilletPose.Framing && Pose != pose)
				framingReach = Pose == ChilletPose.Curious ? this[Joint.Reach] : 0;
			Pose = pose;
			greeting = false;
			age = 0;
			if (pose == ChilletPose.Playing) playVariant = (playVariant + 1) % 3;
			// Retarget the same rig without resetting joint positions or velocities.
		}

		public void Advance(double seconds, bool hovered)
		{
			time += seconds;
			age += seconds;
			if ((Pose == ChilletPose.Playing && age >= 1.42) || (Pose == ChilletPose.Celebrating && age >= 2.35)
				|| (Pose == ChilletPose.Waking && age >= 0.92))
				SetPose(hovered ? ChilletPose.Curious : ChilletPose.Idle);

			Evaluate();
			for (int i = 0; i < value.Length; i++)
			{
				// The lift follows a timed curve with an exact hold before the glasses appear.
				// On interruption the usual joint damping brings the paw back to rest.
				if (aiEnabled && i == (int)Joint.PushGlasses)
				{
					value[i] = target[i];
					speed[i] = 0;
					continue;
				}
				double rate = Response((Joint)i);
				double offset = value[i] - target[i];
				double slope = speed[i] + rate * offset;
				double decay = Math.Exp(-rate * seconds);
				value[i] = (float)(target[i] + (offset + slope * seconds) * decay);
				speed[i] = (float)((speed[i] - rate * slope * seconds) * decay);
			}
		}

		private static double Response(Joint joint)
		{
			switch (joint)
			{
				case Joint.TailBase: return 13;
				case Joint.TailTip: return 8;
				case Joint.LeftEar: return 16;
				case Joint.RightEar: return 12;
				case Joint.Blink: return 58;
				case Joint.LeftPaw: case Joint.RightPaw: case Joint.Finder: return 18;
				default: return 24;
			}
		}

		private void Set(Joint j, float v) => target[(int)j] = v;
		private static float Sin(double t) => (float)Math.Sin(t);
		private static float SmoothStep(double progress)
		{
			float t = (float)Math.Max(0, Math.Min(1, progress));
			return t * t * (3 - 2 * t);
		}

		private static float Beat(double t, double from, double until)
		{
			if (t <= from || t >= until) return 0;
			float s = Sin(Math.PI * (t-from) / (until-from));
			return s*s;
		}

		private void Evaluate()
		{
			Array.Clear(target, 0, target.Length);
			if (aiEnabled)
			{
				double t = GlassesAge;
				Set(Joint.Glasses, t >= GlassesReveal ? 1 : 0);
				float lift = t < PawAtTop
					? initialPawLift + (1 - initialPawLift) * SmoothStep(t / PawAtTop)
					: 1 - SmoothStep((t - PawLowering) / (PawAtRest - PawLowering));
				Set(Joint.PushGlasses, lift);
			}
			float breath = Sin(time*2.65);
			float flick = Beat(time%6.1,2.2,2.48) - 0.5f*Beat(time%6.1,2.48,2.79);
			Set(Joint.Curl,0.22f+0.12f*Sin(time*1.36));
			float nod=Beat(time%4.08,0,1.36);
			Set(Joint.Tilt,-3+4*nod); Set(Joint.Reach,2*breath-2*nod);
			Set(Joint.Jaw,0.12f*nod);
			Set(Joint.Stretch,0.016f*breath); Set(Joint.Sway,2.7f*Sin(time*1.5));
			Set(Joint.LeftEar,-6+3*breath+21*flick); Set(Joint.RightEar,4-3*breath+7*flick);
			Set(Joint.TailBase,5*Sin(time*1.8)); Set(Joint.TailTip,12*Sin(time*1.8-0.65));
			Set(Joint.LeftPaw,13+4*breath); Set(Joint.RightPaw,-19+3*breath);
			Set(Joint.GazeX,0.18f*Sin(time*0.87));
			Set(Joint.Blush,0.48f);

			double blinkTime = time % 6.7;
			float blink = Math.Max(Beat(blinkTime,1.9,2.15), Math.Max(Beat(blinkTime,4.8,5.07), Beat(blinkTime,5.12,5.34)));
			Set(Joint.Blink,Pose==ChilletPose.Playing || Pose==ChilletPose.Celebrating ? 0 : blink);
			switch (Pose)
			{
				case ChilletPose.Converting:
					Type();
					break;
				case ChilletPose.Sleeping:
					Doze();
					break;
				case ChilletPose.Waking:
					Wake();
					break;
				case ChilletPose.Idle:
					Set(Joint.Convergence,0.65f);
					Set(Joint.Tilt,20+1.5f*nod);
					Set(Joint.LeftPaw,-2+2*breath); Set(Joint.LeftReach,1);
					Set(Joint.RightPaw,-6-2*breath); Set(Joint.RightReach,0.92f);
					Set(Joint.RightShoulderInset,8);
					Set(Joint.Jaw,0);
					break;
				case ChilletPose.Curious:
					float peek = Beat(age%3.8,0.04,0.49) + 0.65f*Beat(age%3.8,0.51,0.92);
					float wave = greeting ? SmoothStep(age/0.24)*(1-SmoothStep((age-0.57)/0.32)) : 0;
					Set(Joint.Curl,-0.28f-peek*0.18f);
					Set(Joint.Reach,10+7*peek-4*Look.Y); Set(Joint.Turn,Look.X*10);
					Set(Joint.Tilt,15+7*Look.X+3*peek); Set(Joint.Sway,5*Look.X);
					Set(Joint.LeftEar,-18+8*Look.Y+23*wave); Set(Joint.RightEar,10-14*peek);
					Set(Joint.LeftPaw,-13-7*peek+wave*(128+22*Sin(17*age))); Set(Joint.LeftReach,0.9f);
					Set(Joint.RightPaw,-3+3*peek); Set(Joint.RightReach,0.92f);
					Set(Joint.RightShoulderInset,8);
					Set(Joint.GazeX,Look.X); Set(Joint.GazeY,Look.Y);
					// Look reaches unit length at the edge of the near-pointer range.
					float near=Math.Max(0,1-Look.X*Look.X-Look.Y*Look.Y);
					Set(Joint.Convergence,near*near);
					Set(Joint.Alert,1); Set(Joint.Blush,0.63f);
					break;
				case ChilletPose.Puzzled:
					float wonder = Beat(age%3.9,0,0.65);
					Set(Joint.Puzzled,1);
					Set(Joint.Tilt,-7-5*wonder+1.6f*breath);
					Set(Joint.Turn,5); Set(Joint.Reach,5+5*wonder+2*breath);
					Set(Joint.Curl,-0.08f); Set(Joint.Sway,0);
					Set(Joint.LeftEar,-7-8*wonder+3*breath); Set(Joint.RightEar,3+9*wonder);
					Set(Joint.GazeX,0.45f+0.35f*wonder); Set(Joint.GazeY,-0.25f*wonder);
					Set(Joint.LeftPaw,-3+2*breath); Set(Joint.LeftReach,1);
					Set(Joint.RightPaw,-7-4*wonder); Set(Joint.RightReach,0.92f);
					Set(Joint.RightShoulderInset,8);
					Set(Joint.Blush,1); Set(Joint.Jaw,0);
					// Let the head turn first, then pop the question mark into place.
					Set(Joint.Question,SmoothStep((age-0.12)/0.16)+0.16f*Beat(age,0.24,0.5));
					break;
				case ChilletPose.Playing:
					Play();
					break;
				case ChilletPose.Framing:
					float scan = Sin(age*2.8);
					Set(Joint.Reach,framingReach+2*breath-2*nod);
					Set(Joint.RightShoulderInset,8);
					Set(Joint.Turn,1.5f*scan); Set(Joint.Tilt,19+1.5f*scan);
					float raised=149+1.5f*breath;
					Set(Joint.LeftPaw,raised); Set(Joint.LeftReach,0.9f);
					Set(Joint.RightPaw,-raised); Set(Joint.RightReach,0.9f);
					Set(Joint.LeftEar,3); Set(Joint.RightEar,-5); Set(Joint.Finder,1);
					Set(Joint.GazeX,0.5f+0.35f*scan); Set(Joint.GazeY,0.35f); Set(Joint.Focus,1);
					break;
				case ChilletPose.Filming:
					// Keep the tripod steady while the head and free paw follow the breathing cycle.
					float glance=Beat(age%5.4,1.1,2.9);
					Set(Joint.Sway,3); Set(Joint.Curl,0.08f*breath);
					Set(Joint.Tilt,-2+2*breath+5*glance); Set(Joint.Turn,4*glance);
					Set(Joint.Reach,-2+4*breath-3*glance);
					Set(Joint.LeftEar,10+4*breath+18*flick); Set(Joint.RightEar,18-4*breath+9*flick);
					Set(Joint.LeftPaw,-1+4*breath); Set(Joint.LeftReach,0.94f);
					Set(Joint.RightPaw,-100+3*breath); Set(Joint.RightReach,1); Set(Joint.Camera,1);
					Set(Joint.Dry,1); Set(Joint.Blush,0.32f);
					Set(Joint.GazeX,0.25f+0.65f*glance); Set(Joint.GazeY,0.7f*glance);
					break;
				case ChilletPose.Celebrating:
					float dance = Sin(age*9);
					Set(Joint.Curl,0.28f+0.39f*dance);
					Set(Joint.Lift,11*Math.Abs(dance)); Set(Joint.Sway,9*dance); Set(Joint.Tilt,-12*dance);
					Set(Joint.Reach,3+5*Math.Abs(dance)); Set(Joint.Stretch,-0.06f+0.1f*Math.Abs(dance));
					Set(Joint.LeftPaw,141+13*dance); Set(Joint.RightPaw,-141+13*dance);
					Set(Joint.LeftReach,1); Set(Joint.RightReach,1);
					Set(Joint.LeftEar,14+12*dance); Set(Joint.RightEar,14-12*dance);
					Set(Joint.TailBase,12*dance); Set(Joint.TailTip,22*Sin(age*9-0.6));
					Set(Joint.Hearts,1); Set(Joint.Blush,1); Set(Joint.Laugh,1);
					Set(Joint.Jaw,-0.12f+0.23f*dance);
					break;
			}
		}

		private void Type()
		{
			float tap=Sin(age*15+0.55*Sin(age*3));
			SweatSlide=SmoothStep((age%3.4-0.45)/1.1);
			float effort=Beat(age%3.4,0.28,1.5);
			Set(Joint.Keyboard,1); Set(Joint.Typing,tap); Set(Joint.Sweat,effort);
			Set(Joint.Tilt,3+3*tap); Set(Joint.Curl,0.4f+0.13f*effort);
			Set(Joint.Reach,-6+2*Sin(age*10)); Set(Joint.Sway,3*tap);
			Set(Joint.LeftEar,-12+5*tap); Set(Joint.RightEar,-8-6*tap);
			Set(Joint.LeftPaw,-5+7*tap); Set(Joint.LeftReach,1);
			Set(Joint.RightPaw,-4+7*tap); Set(Joint.RightReach,1);
			Set(Joint.Dry,1); Set(Joint.GazeX,0.6f*tap); Set(Joint.GazeY,1);
			Set(Joint.Blush,0.75f); Set(Joint.TailTip,16*Sin(age*5));
		}

		private void Doze()
		{
			float yawn=Beat(age,0.12,1.85);
			float settle=SmoothStep((age-1.15)/1.25);
			float breath=Sin(age*1.85);
			Set(Joint.Blink,0.88f*SmoothStep(age/0.8));
			Set(Joint.OpenMouth,yawn); Set(Joint.Snooze,settle);
			Set(Joint.Tilt,12+9*settle-10*yawn+1.3f*breath);
			Set(Joint.Stretch,0.014f*breath-0.04f*settle);
			Set(Joint.Curl,0.45f+0.63f*settle-0.55f*yawn);
			Set(Joint.Reach,-5-14*settle+10*yawn+2*breath);
			Set(Joint.LeftEar,-14-24*settle+4*yawn); Set(Joint.RightEar,-10-23*settle);
			Set(Joint.LeftPaw,-6+5*settle); Set(Joint.LeftReach,0.95f);
			Set(Joint.RightPaw,-6-6*settle); Set(Joint.RightReach,0.92f);
			Set(Joint.RightShoulderInset,8); Set(Joint.TailTip,4*breath);
			Set(Joint.TailBase,2*breath); Set(Joint.Sway,breath); Set(Joint.Jaw,0);
		}

		private void Wake()
		{
			float jump=Beat(age,0,0.37), land=Beat(age,0.32,0.62);
			float follow=SmoothStep((age-0.3)/0.55);
			Set(Joint.Alert,1); Set(Joint.Blink,Beat(age,0.45,0.6));
			Set(Joint.Surprise,Beat(age,0.04,0.64)); Set(Joint.OpenMouth,0.62f*Beat(age,0,0.55));
			Set(Joint.Reach,6+8*jump-6*land); Set(Joint.Curl,-0.21f+0.28f*land);
			Set(Joint.Lift,9*jump); Set(Joint.Tilt,4-7*jump+(11+7*Look.X)*follow);
			Set(Joint.LeftEar,17*jump-16*land); Set(Joint.RightEar,19*jump-12*land);
			Set(Joint.LeftPaw,65*jump-12); Set(Joint.LeftReach,1);
			Set(Joint.RightPaw,-54*jump-5); Set(Joint.RightReach,0.92f);
			Set(Joint.RightShoulderInset,8); Set(Joint.TailTip,24*jump-13*land);
			Set(Joint.Turn,10*Look.X*follow); Set(Joint.GazeX,Look.X*follow); Set(Joint.GazeY,Look.Y*follow);
		}

		private void Play()
		{
			float prep = Beat(age,0,0.24), leap = Beat(age,0.17,0.80), land = Beat(age,0.68,1.04);
			float wave = Sin(age*14);
			Set(Joint.Stretch,-0.12f*prep+0.07f*leap-0.11f*land);
			Set(Joint.Reach,-8*prep+7*leap); Set(Joint.Lift,22*leap);
			Set(Joint.TailBase,15*prep-22*leap); Set(Joint.TailTip,24*prep-32*leap+19*land);
			Set(Joint.LeftEar,18*prep-21*leap+19*land); Set(Joint.RightEar,23*prep-12*leap+15*land);
			Set(Joint.Blush,1);
			Set(Joint.LeftReach,1); Set(Joint.RightReach,1);
			if (playVariant == 0)
			{
				Set(Joint.Curl,0.55f*prep-0.12f*leap+0.62f*land);
				Set(Joint.Tilt,-12+6*wave); Set(Joint.Sway,-6*leap);
				Set(Joint.LeftPaw,65+68*leap); Set(Joint.RightPaw,-88-56*leap);
				Set(Joint.Tongue,1);
				Set(Joint.Jaw,-0.34f+0.42f*Beat(age%0.60,0.05,0.55));
			}
			else if (playVariant == 1)
			{
				wave=Sin(age*2*Math.PI/0.76);
				Set(Joint.Lift,3*land); Set(Joint.Stretch,-0.035f-0.035f*wave);
				Set(Joint.Curl,0.33f+0.52f*wave);
				Set(Joint.Tilt,14*wave); Set(Joint.Sway,-9*wave); Set(Joint.Turn,6*wave);
				Set(Joint.TailBase,15*wave); Set(Joint.TailTip,28*Sin(age*14-0.7));
				Set(Joint.LeftPaw,83-23*wave); Set(Joint.RightPaw,-83-23*wave);
				Set(Joint.Dizzy,1);
			}
			else
			{
				float nuzzle = Beat(age,0.15,0.7)+0.75f*Beat(age,0.72,1.28);
				Set(Joint.Lift,0); Set(Joint.Stretch,-0.04f-0.07f*nuzzle);
				Set(Joint.Curl,1.0f);
				Set(Joint.Tilt,6+8*nuzzle); Set(Joint.Reach,-7-6*nuzzle); Set(Joint.Sway,4*wave);
				Set(Joint.LeftEar,16+13*nuzzle); Set(Joint.RightEar,14+10*nuzzle);
				Set(Joint.LeftPaw,145+15*nuzzle); Set(Joint.RightPaw,-145-15*nuzzle);
				Set(Joint.HeartEyes,1); Set(Joint.Hearts,0.8f);
			}
		}
	}
}
