using System;

namespace DeskSpider
{
    /// <summary>
    /// Two spiders face to face. They circle, and every round one of them lands a bite; the stronger
    /// species is more likely to. Four bites and it is over. Poking or picking up either one ends it early.
    /// </summary>
    internal sealed class Fight
    {
        const int Lives = 4;
        public readonly Spider Attacker, Defender;
        readonly PetManager mgr;
        float cx, cy, angle, spin, round = 0.9f, lunge;
        bool attackerBites;
        int attackerHurt, defenderHurt;
        public bool Over { get; private set; }

        public Fight(PetManager mgr, Spider attacker, Spider defender)
        {
            this.mgr = mgr; Attacker = attacker; Defender = defender;
            cx = (attacker.X + defender.X) / 2; cy = (attacker.Y + defender.Y) / 2;
            angle = (float)Math.Atan2(defender.Y - attacker.Y, defender.X - attacker.X);
            spin = M.Chance(0.5f) ? 0.5f : -0.5f;
            attacker.BeginFight(defender);
            defender.BeginFight(attacker);
        }

        /// <summary>The chance that the first one lands the next bite.</summary>
        public static float BiteChance(int strength, int other) => strength / (float)(strength + other);

        public void Update(float dt)
        {
            if (Over) return;
            if (!mgr.S.Violence || !Attacker.IsFighting(Defender) || !Defender.IsFighting(Attacker)) { Stop(); return; }

            var b = mgr.ScreenAt(cx, cy);
            float room = 45 * Math.Max(Attacker.K, Defender.K);
            cx = M.Approach(cx, M.Clamp(cx, b.Left + room, b.Right - room), 90 * dt);
            cy = M.Approach(cy, M.Clamp(cy, b.Top + room, b.Bottom - room), 90 * dt);
            if (M.Chance(dt * 0.4f)) spin = -spin;
            angle += spin * dt;

            round -= dt;
            lunge = Math.Max(0, lunge - dt / 0.35f);
            if (round <= 0)
            {
                if (attackerHurt >= Lives || defenderHurt >= Lives)
                {
                    Over = true;
                    bool won = defenderHurt >= Lives;
                    mgr.FinishFight(won ? Attacker : Defender, won ? Defender : Attacker);
                    return;
                }
                attackerBites = M.Chance(BiteChance(Attacker.Theme.Strength, Defender.Theme.Strength));
                if (attackerBites) defenderHurt++; else attackerHurt++;
                lunge = 1;
                round = M.Rnd(0.7f, 1.4f);
            }

            float push = (float)Math.Sin(lunge * Math.PI);
            Place(Attacker, -1, attackerBites ? push : -push * 0.6f, dt);
            Place(Defender, 1, attackerBites ? -push * 0.6f : push, dt);
        }

        void Place(Spider s, int side, float push, float dt)
        {
            float d = side * (21 - push * 9) * s.K;
            s.FightAt(cx + (float)Math.Cos(angle) * d, cy + (float)Math.Sin(angle) * d, side < 0 ? angle : angle + (float)Math.PI, dt);
        }

        void Stop()
        {
            Over = true;
            Attacker.EndFight();
            Defender.EndFight();
        }
    }
}
