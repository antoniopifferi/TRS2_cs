using System;
using TypeData = System.UInt32;

namespace TRS2 {
    // One Region of Interest: definition frozen by Run.InitRoi, results updated by Calc
    public sealed class Roi {
        public static int NumBins;       // set by Run.InitRoi
        public static double BinWidth;   // ps
        public static int Zoom;          // zoom ROI frozen at Init, -1 = none

        public int Page, First, Last; public double Fract;   // definition, copied from Set.Roi (range clipped to the histogram)
        public bool Valid;   // page exists and First <= Last
        public bool Show;    // computed in the loop: all ROIs if ShowRoi, else only the zoom ROI

        public long Area; public uint Max; public double Peak, Width;   // results: counts, counts, ps, ps

        public void Calc(ReadOnlySpan<TypeData> slice) {
            if (!Valid) return;
            var h = slice.Slice(Page * NumBins + First, Last - First + 1);
            long area = 0; uint max = 0; int iMax = 0;
            for (int i = 0; i < h.Length; i++) {
                area += h[i];
                if (h[i] > max) { max = h[i]; iMax = i; }
            }
            Area = area; Max = max;
            Peak = (First + iMax) * BinWidth;
            Width = (Fract == 0 ? Last - First : CalcWidth(h, iMax, Fract * max)) * BinWidth;
        }

        // Distance (bins) between the two crossings of level around the peak, linearly interpolated
        private static double CalcWidth(ReadOnlySpan<TypeData> h, int iMax, double level) {
            int l = iMax, r = iMax;
            while (l > 0 && h[l - 1] >= level) l--;
            while (r < h.Length - 1 && h[r + 1] >= level) r++;
            double left  = l > 0            ? l - (h[l] - level) / ((double)h[l] - h[l - 1]) : l;
            double right = r < h.Length - 1 ? r + (h[r] - level) / ((double)h[r] - h[r + 1]) : r;
            return right - left;
        }
    }
}
