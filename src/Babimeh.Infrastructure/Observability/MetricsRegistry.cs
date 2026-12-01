using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Babimeh.Infrastructure.Observability;

/// <summary>
/// In-process metrics registry that renders Prometheus text exposition format.
/// (NFR-OPS-001..005).
/// </summary>
public sealed class MetricsRegistry
{
    private readonly ConcurrentDictionary<string, CounterState> _counters = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, double> _gauges = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, HistogramState> _histograms = new(StringComparer.Ordinal);

    public void IncrementCounter(string name, double value = 1, IReadOnlyDictionary<string, string>? labels = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var key = Key(name, labels);
        _counters.AddOrUpdate(
            key,
            _ => new CounterState(name, labels, value),
            (_, existing) => existing with { Value = existing.Value + value });
    }

    public void SetGauge(string name, double value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _gauges[name] = value;
    }

    public void ObserveHistogram(string name, double value, IReadOnlyDictionary<string, string>? labels = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var key = Key(name, labels);
        _histograms.AddOrUpdate(
            key,
            _ => new HistogramState(name, labels, 1, value),
            (_, existing) => existing with { Count = existing.Count + 1, Sum = existing.Sum + value });
    }

    public string Render()
    {
        var builder = new StringBuilder(4096);

        foreach (var counter in _counters.Values.OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            builder.Append(counter.Name).Append(FormatLabels(counter.Labels)).Append(' ')
                .Append(counter.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        foreach (var histogram in _histograms.Values.OrderBy(h => h.Name, StringComparer.Ordinal))
        {
            var baseLabels = histogram.Labels ?? new Dictionary<string, string>();
            var countLabels = WithExtra(baseLabels, "le", "+Inf");
            builder.Append(histogram.Name).Append("_count").Append(FormatLabels(countLabels)).Append(' ')
                .Append(histogram.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
            builder.Append(histogram.Name).Append("_sum").Append(FormatLabels(baseLabels)).Append(' ')
                .Append(histogram.Sum.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        foreach (var gauge in _gauges.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            builder.Append(gauge.Key).Append(' ')
                .Append(gauge.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        return builder.ToString();
    }

    private static string Key(string name, IReadOnlyDictionary<string, string>? labels) =>
        labels is null || labels.Count == 0
            ? name
            : $"{name}{FormatLabels(labels)}";

    private static string FormatLabels(IReadOnlyDictionary<string, string>? labels)
    {
        if (labels is null || labels.Count == 0)
        {
            return string.Empty;
        }

        var parts = labels
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}=\"{pair.Value}\"");
        return "{" + string.Join(",", parts) + "}";
    }

    private static Dictionary<string, string> WithExtra(
        IReadOnlyDictionary<string, string> labels,
        string key,
        string value)
    {
        var merged = new Dictionary<string, string>(labels, StringComparer.Ordinal) { [key] = value };
        return merged;
    }

    private sealed record CounterState(
        string Name,
        IReadOnlyDictionary<string, string>? Labels,
        double Value);

    private sealed record HistogramState(
        string Name,
        IReadOnlyDictionary<string, string>? Labels,
        long Count,
        double Sum);
}
