using System;
using System.Drawing;

namespace DeskSpider
{
    /// <summary>Eight feet that stay planted while the body moves and step in an alternating gait.</summary>
    internal sealed class Legs
    {
        static readonly int[] GroupA = { 0, 5, 2, 7 }, GroupB = { 4, 1, 6, 3 };
        public readonly PointF[] Feet = new PointF[8];
        readonly PointF[] stepFrom = new PointF[8];
        readonly float[] stepT = new float[8];

        /// <summary>Puts every foot at its resting spot.</summary>
        public void Reset(float x, float y, float heading, float k, Theme theme, float tuck)
        {
            for (int i = 0; i < 8; i++)
                Place(i, Renderer.ToWorld(Renderer.RestFootLocal(i, theme, tuck), x, y, heading, k));
        }

        public void Place(int i, PointF p) { Feet[i] = p; stepT[i] = -1; }

        /// <summary>Moves the feet along with the body. Returns true while any foot is in the air.</summary>
        public bool Update(float x, float y, float heading, float velX, float velY, float k, Theme theme, float tuck, float dt)
        {
            float speed = M.Len(velX, velY);
            // each foot lands a little ahead of its resting spot and lifts when it trails equally far behind
            float lead = Math.Min(6.5f, speed / k * 0.05f) * k;
            float thresh = Math.Max(5f * k, lead * 1.6f);
            float stepDur = M.Clamp(0.13f - speed / k * 0.00018f, 0.045f, 0.13f);
            bool any = false;
            bool aStepping = AnyStepping(GroupA), bStepping = AnyStepping(GroupB);

            for (int i = 0; i < 8; i++)
            {
                var rest = Renderer.ToWorld(Renderer.RestFootLocal(i, theme, tuck), x, y, heading, k);
                var target = new PointF(rest.X + (speed > 0 ? velX / speed * lead : 0), rest.Y + (speed > 0 ? velY / speed * lead : 0));
                if (stepT[i] >= 0)
                {
                    stepT[i] += dt / stepDur;
                    float t = Math.Min(1, stepT[i]);
                    float e = t * t * (3 - 2 * t);
                    Feet[i] = new PointF(stepFrom[i].X + (target.X - stepFrom[i].X) * e, stepFrom[i].Y + (target.Y - stepFrom[i].Y) * e);
                    if (stepT[i] >= 1) stepT[i] = -1;
                    any = true;
                    continue;
                }
                float dist = M.Len(Feet[i].X - target.X, Feet[i].Y - target.Y);
                bool inA = i == 0 || i == 5 || i == 2 || i == 7;
                bool otherStepping = inA ? bStepping : aStepping;
                if ((dist > thresh && !otherStepping) || dist > thresh * 1.8f || (speed < 1 && dist > 2.2f * k && !otherStepping && M.Chance(dt * 3)))
                {
                    stepFrom[i] = Feet[i];
                    stepT[i] = 0;
                    if (inA) aStepping = true; else bStepping = true;
                    any = true;
                }
            }
            return any;
        }

        bool AnyStepping(int[] group)
        {
            foreach (int i in group) if (stepT[i] >= 0) return true;
            return false;
        }
    }
}
