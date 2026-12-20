using System;

namespace DeskSpider
{
    internal static class M
    {
        public static readonly Random Rng = new Random();
        public static float Rnd(float a, float b) => a + (float)Rng.NextDouble() * (b - a);
        public static bool Chance(float p) => Rng.NextDouble() < p;
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Approach(float v, float target, float step) =>
            v < target ? Math.Min(target, v + step) : Math.Max(target, v - step);
        public static float Len(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        public const float Deg = 180f / (float)Math.PI;

        public static float LerpAngle(float a, float b, float t)
        {
            float d = ((b - a) % 360 + 540) % 360 - 180;
            return a + d * t;
        }
    }
}
