using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TRS2 {
    // Points (x, y) read from a text file: positions of a stepper, optical properties
    public static class Table {
        // Numbers of each row of a .pos file: label, position, and optionally the end of the interval. Rows with less than 2 columns are ignored
        public static List<double[]> ReadPos(string path) {
            List<double[]> rows = [];
            foreach (string row in File.ReadLines(path)) {
                string[] fields = row.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length < 2) continue;
                rows.Add(fields.Take(3).Select(f => double.TryParse(f, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value
                    : throw new InvalidDataException($"Invalid number in {path}: {f}")).ToArray());
            }
            return rows;
        }

        public static void WritePos(string path, List<double[]> rows) =>
            File.WriteAllLines(path, rows.Select(r => string.Join("\t", r.Select(v => v.ToString("G10", CultureInfo.InvariantCulture)))));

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
