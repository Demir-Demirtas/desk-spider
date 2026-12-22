using System;
using System.Drawing;

namespace DeskSpider
{
    /// <summary>
    /// Prey, or what is left of a dead spider, wrapped in silk. A spider wraps it, ties it to its web and eats it
    /// when it gets hungry. It is only redrawn while something happens to it. Click-through.
    /// </summary>
    internal sealed class Bundle : LayeredWindow
    {
        public readonly Spider Keeper;
        /// <summary>What is inside, the way it goes into a sentence.</summary>
        public readonly string Contents;
        public readonly bool Golden;
        public readonly float K;
        public float X, Y;
        /// <summary>How many percent it still feeds.</summary>
        public float Food { get; private set; }
        /// <summary>The web it hangs in; null while it lies on the screen.</summary>
        public Web In { get; private set; }
        /// <summary>Half its length when it is wrapped, in pixels.</summary>
        public float Extent => halfLength * K;
        /// <summary>How far the picture may reach from the centre, in pixels.</summary>
        public float Reach => size / 2f;
        public bool Unfinished => wrapped < 1 || (In != null && tied < 1);

        readonly PreyInfo prey;    // one of these two is inside
        readonly Theme spider;
        readonly float heading, eaten, fullFood, halfLength, halfWidth;
        readonly int size, seed = M.Rng.Next(1000);
        float wrapped, tied, drawnFood, twitch;
        PointF spot;

        public Bundle(Spider owner, PreyInfo info, float food, float x, float y, float heading, float k) : base(true)
        {
            Keeper = owner; prey = info; Contents = info.Name; Golden = info.Kind == PreyKind.GoldenFly;
            Food = drawnFood = food; fullFood = info.Food;
            X = x; Y = y; this.heading = heading; K = k;
            halfLength = info.HalfLength; halfWidth = info.HalfWidth;
            size = (int)Math.Ceiling((halfLength * 2 + 44) * k);
            EnsureSurface(size, size);
        }

        public Bundle(Spider owner, Corpse c) : base(true)
        {
            Keeper = owner; spider = c.Theme; Contents = c.PetName; eaten = c.Eaten;
            Food = drawnFood = fullFood = (1 - c.Eaten) * 100;
            X = c.X; Y = c.Y; heading = c.Heading; K = c.K;
            float belly = Renderer.Belly(eaten);
            halfLength = spider.AbdW * belly + spider.CephW * 0.5f + 4.5f;
            halfWidth = Math.Max(spider.AbdH * belly, spider.CephH) + 2;
            size = (int)(c.Radius * 2);
            EnsureSurface(size, size);
        }

        /// <summary>Gives it a place in a web. It still has to be tied down there.</summary>
        public void HangIn(Web web, PointF at)
        {
            In = web; spot = at; tied = 0;
            web.Larder.Add(this);
        }

        /// <summary>The spider keeps winding silk around it, then ties it down. Returns true when that is done.</summary>
        public bool Wrap(float dt)
        {
            if (wrapped < 1)
            {
                wrapped = Math.Min(1, wrapped + dt / (3.5f + halfLength * 0.25f));
                twitch += dt;
            }
            else if (In != null)
            {
                tied = Math.Min(1, tied + dt / 1.6f);
                float dx = spot.X - X, dy = spot.Y - Y, d = M.Len(dx, dy), move = Math.Min(d, 30 * K * dt);
                if (tied >= 1) { X = spot.X; Y = spot.Y; }
                else if (d > 0.01f) { X += dx / d * move; Y += dy / d * move; }
            }
            Render();
            return !Unfinished;
        }

        /// <summary>Drags it along behind the spider like something on a leash.</summary>
        public void Drag(float toX, float toY, float leash)
        {
            float dx = X - toX, dy = Y - toY, d = M.Len(dx, dy);
            if (d <= leash) return;
            X = toX + dx / d * leash; Y = toY + dy / d * leash;
            Put();
        }

        public void Eat(float amount)
        {
            Food = Math.Max(0, Food - amount);
            if (drawnFood - Food > 1) Render();
        }

        public void Render()
        {
            drawnFood = Food;
            Clear();
            float c = size / 2f;
            // prey keeps struggling until the silk gets too tight
            float jerk = prey != null && wrapped < 0.6f ? (0.6f - wrapped) * K : 0;
            float cx = c + (float)Math.Sin(twitch * 37) * jerk, cy = c + (float)Math.Cos(twitch * 29) * jerk;
            float left = (float)Math.Sqrt(Food / fullFood), s = K * (spider != null || prey.Big ? 0.5f + 0.5f * left : 0.65f + 0.35f * left);
            if (prey != null) Renderer.DrawPrey(G, cx, cy, heading, s, prey.Kind, false, 0, K, wrapped);
            else Renderer.DrawRemains(G, cx, cy, heading, s, spider, eaten, 0, wrapped);
            // a spider's body sits a little behind its centre
            float back = spider != null ? (spider.AbdW * Renderer.Belly(eaten) * 2 + 1.5f - spider.CephW - 6) / 2 * s : 0;
            Renderer.DrawSilk(G, cx - (float)Math.Cos(heading) * back, cy - (float)Math.Sin(heading) * back, heading, s, halfLength, halfWidth, wrapped, tied, seed);
            if (!Visible) Show();
            Put();
        }

        void Put() => Present((int)(X - size / 2f), (int)(Y - size / 2f));

        protected override void Dispose(bool disposing)
        {
            In?.Larder.Remove(this);
            base.Dispose(disposing);
        }
    }
}
