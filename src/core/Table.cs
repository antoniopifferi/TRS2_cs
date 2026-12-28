using System.Collections.Generic;

namespace TRS2 {
    // Points (x, y) read from a text file: positions of a stepper, optical properties
    public static class Table {
        // Value at x: the point itself, or the linear interpolation between the two adjacent points. null = x is outside the points
        public static double? Interp(List<(double x, double y)> points, double x) {
            (double x, double y)? low = null, high = null;
            foreach (var p in points) {
                if (p.x <= x && (low == null || p.x >= low.Value.x)) low = p;
                if (p.x >= x && (high == null || p.x <= high.Value.x)) high = p;
            }
            if (low == null || high == null) return null;
            var (a, b) = (low.Value, high.Value);
            return a.x == b.x ? a.y : a.y + (b.y - a.y) * (x - a.x) / (b.x - a.x);
        }
    }
}
