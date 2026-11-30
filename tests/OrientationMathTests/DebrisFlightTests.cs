using NOReplay;

namespace NOReplay.OrientationTests
{
    static class DebrisFlightTests
    {
        public static int Failed;

        public static void Run()
        {
            var arc = DebrisFlight.FromVelocity(12f, 8f, -3f);
            var again = DebrisFlight.FromVelocity(12f, 8f, -3f);
            Expect(arc.Vx == 12f && arc.Vy == 8f && arc.Vz == -3f, "the stored detach velocity is the throw");
            Expect(arc.Spin == again.Spin && arc.Ax == again.Ax && arc.Ay == again.Ay && arc.Az == again.Az,
                "the same velocity repeats the tumble");
            Expect(arc.Spin > 1f, "the piece tumbles");

            DebrisFlight.Place(0f, 10f, 40f, -5f, arc, 0f, out float x0, out float y0, out float z0);
            Expect(Near(x0, 10f) && Near(y0, 40f) && Near(z0, -5f), "age zero is the detach pose");

            const float g = WreckThrow.Gravity;
            DebrisFlight.Place(1f, 0f, 100f, 0f, DebrisFlight.FromVelocity(0f, 0f, 0f), -1000f,
                out _, out float yFall, out _);
            Expect(Near(yFall, 100f - 0.5f * g), "one second of free fall is half g t squared");

            float hit = DebrisFlight.ImpactTime(20f, 6f, 0f);
            Expect(hit > 0.2f && hit < 4f, "an upward throw comes back down, hit=" + hit.ToString("0.00"));
            var up = DebrisFlight.FromVelocity(4f, 6f, 0f);
            DebrisFlight.Place(hit, 0f, 20f, 0f, up, 0f, out float xh, out float yh, out float zh);
            DebrisFlight.Place(hit + 9f, 0f, 20f, 0f, up, 0f, out float xr, out float yr, out float zr);
            Expect(Near(yh, 0f) && Near(yr, 0f), "impact and the rest both sit on the ground");
            Expect(Near(xh, xr) && Near(zh, zr), "the piece does not slide after it lands");

            DebrisFlight.Place(0.4f, 0f, 20f, 0f, up, 0f, out float xa, out float ya, out float za);
            DebrisFlight.Place(hit + 3f, 0f, 20f, 0f, up, 0f, out _, out _, out _);
            DebrisFlight.Place(0.4f, 0f, 20f, 0f, up, 0f, out float xb, out float yb, out float zb);
            Expect(xa == xb && ya == yb && za == zb, "seeking back to the same age repeats the place");
            Expect(ya > 0f, "that earlier age is still in the air");

            Expect(DebrisFlight.ImpactTime(0f, 0f, 0f) == 0f, "a piece born on the ground is already at rest");
            float spinAir = DebrisFlight.SpinAge(0.3f, 20f, 6f, 0f);
            float spinRest = DebrisFlight.SpinAge(hit + 4f, 20f, 6f, 0f);
            Expect(Near(spinAir, 0.3f), "tumble follows the clock while airborne");
            Expect(Near(spinRest, hit), "tumble stops when the piece rests");

            DebrisFlight.SplitOffset(0, 3, hit * 0.5f, hit, 9, out float sx, out _, out float sz);
            Expect(sx == 0f && sz == 0f, "no split before impact");
            DebrisFlight.SplitOffset(0, 1, hit + 2f, hit, 9, out float ox, out _, out float oz);
            Expect(ox == 0f && oz == 0f, "a single mesh does not split");
            DebrisFlight.SplitOffset(1, 3, hit + 2f, hit, 9, out float fx, out float fy, out float fz);
            DebrisFlight.SplitOffset(1, 3, hit + 5f, hit, 9, out float gx, out float gy, out float gz);
            Expect(fy == 0f && gy == 0f, "the split stays on the ground plane");
            Expect(Near(fx, gx) && Near(fz, gz), "the split holds still once it has opened");
            Expect(fx * fx + fz * fz > 0.05f, "the opened split leaves the parent");

            if (Failed == 0) System.Console.WriteLine("debris flight ok");
        }

        static bool Near(float a, float b) => System.Math.Abs(a - b) < 0.05f;

        static void Expect(bool ok, string name)
        {
            if (ok) return;
            Failed++;
            System.Console.Error.WriteLine("FAIL " + name);
        }
    }
}
