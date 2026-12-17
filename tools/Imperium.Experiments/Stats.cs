using System;
using System.Collections.Generic;
using System.Linq;

namespace Imperium.Experiments;

internal static class Stats
{
    internal static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) return double.NaN;
        double position = p * (sorted.Count - 1);
        int lower = (int)Math.Floor(position);
        int upper = (int)Math.Ceiling(position);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
    }

    internal static double[] Distribution(IEnumerable<double> values)
    {
        double[] sorted = values.OrderBy(v => v).ToArray();
        return new[] { sorted[0], Percentile(sorted, 0.1), Percentile(sorted, 0.5), Percentile(sorted, 0.9), sorted[^1], sorted.Average() };
    }

    /// <summary>Gini coefficient of non-negative values (0 = equal, 1 = one holds everything).</summary>
    internal static double Gini(IReadOnlyList<double> values)
    {
        double[] sorted = values.Select(v => Math.Max(0, v)).OrderBy(v => v).ToArray();
        double sum = sorted.Sum();
        if (sorted.Length == 0 || sum <= 0) return 0;
        double weighted = 0;
        for (int i = 0; i < sorted.Length; i++) weighted += (i + 1) * sorted[i];
        return 2 * weighted / (sorted.Length * sum) - (sorted.Length + 1.0) / sorted.Length;
    }
}
