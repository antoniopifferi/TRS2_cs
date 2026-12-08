using System;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    // Test device that simulates a realistic TRS measurement from the values in DosPage (1 detector, 1 board)
    public class SpcDos : Spc {
        private double _seconds;
        private TypeData[] _staging = [];

        protected override void InitDev() {
            _staging = new TypeData[Set.Spc.NumBins];
        }
        protected override void CloseDev() { }
        protected override void StartDev() { }
        protected override void StopDev() { }
        protected override void SetTimeDev(double seconds) { _seconds = seconds; }
        protected override void WaitDev() { System.Threading.Thread.Sleep((int)(_seconds * 1000)); }

        protected override void GetDev() {
            double binWidth = Set.Spc.BinWidth; // ps
            double rho = Get("Rho"); // cm
            double mua = Get("Mua"); // cm-1
            double mus = Get("Mus"); // cm-1 (reduced)
            double v = Konst.TEST_V; // cm/ps
            double z0 = 1.0 / mus; // cm

            // A = K * Power * Responsivity * AcqTime
            double k = z0 * Math.Pow(3.0 * mus / (4.0 * Math.PI * v), 1.5); // R(rho,t) = k * t^-5/2 * exp(...) [cm-2 ps-1]
            double photons = Get("Power") * 1e-3 * Get("Lambda") * 1e-9 / (Konst.PLANCK * Konst.C_LIGHT); // mW -> photons/s
            double collect = Get("Responsivity") * 1e-2 / Math.PI; // mm2 sr -> cm2, Lambertian radiance R/pi
            double a = k * photons * collect * _seconds;

            for (int ib = 0; ib < _staging.Length; ib++) {
                double t = (ib + 0.5) * binWidth;
                double mean = a * binWidth * Math.Pow(t, -2.5) * Math.Exp(-mua * v * t - 3.0 * mus * (rho * rho + z0 * z0) / (4.0 * v * t));
                _staging[ib] = Poisson(mean);
            }
        }

        protected override void CopyDev(Span<TypeData> destination) {
            _staging.AsSpan().CopyTo(destination);
        }

        protected override void ClearDev() {
            _staging.AsSpan().Clear();
        }

        private static double Get(string param) => Set.Dos.First(d => d.Param == param).Value;

        // Poisson sample: exact (Knuth) for small mean, Gaussian approximation for large mean
        private static TypeData Poisson(double mean) {
            if (mean < 30) {
                double l = Math.Exp(-mean), p = 1.0;
                int n = -1;
                do { n++; p *= Random.Shared.NextDouble(); } while (p > l);
                return (TypeData)n;
            }
            double g = Math.Sqrt(-2.0 * Math.Log(1.0 - Random.Shared.NextDouble())) * Math.Cos(2.0 * Math.PI * Random.Shared.NextDouble());
            return (TypeData)Math.Clamp(Math.Round(mean + Math.Sqrt(mean) * g), 0, TypeData.MaxValue);
        }
    }
}
