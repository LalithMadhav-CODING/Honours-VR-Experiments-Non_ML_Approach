using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Adds extra columns to the per-frame log (e.g. the estimator's per-object
/// A/H/S/M/B scores from Milestone 2 on). Register with
/// <see cref="SessionLogger.RegisterColumns"/> before recording starts.
/// <see cref="ColumnNames"/> is read once when a recording starts and that
/// column set is used for the whole recording.
/// </summary>
public interface ISessionLogColumns
{
    /// <summary>Column names, in order. Read once at the start of each recording.</summary>
    IReadOnlyList<string> ColumnNames { get; }

    /// <summary>Append one value per column returned at recording start, in the same order.</summary>
    void WriteValues(SessionLogRow row);
}

/// <summary>
/// Builds one CSV row: invariant culture ("." decimals), blanks for missing
/// values, quoting only when a text value needs it.
/// </summary>
public sealed class SessionLogRow
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly StringBuilder sb = new StringBuilder(1024);

    public int Count { get; private set; }

    public void Clear()
    {
        sb.Clear();
        Count = 0;
    }

    public string Text => sb.ToString();

    private void Separator()
    {
        if (Count > 0) sb.Append(',');
        Count++;
    }

    public void AddBlank()
    {
        Separator();
    }

    public void AddBlank(int n)
    {
        for (int i = 0; i < n; i++) Separator();
    }

    public void Add(float value)
    {
        Separator();
        if (float.IsNaN(value) || float.IsInfinity(value)) return; // blank
        sb.Append(value.ToString("0.######", Inv));
    }

    public void Add(double value, string format = "0.######")
    {
        Separator();
        if (double.IsNaN(value) || double.IsInfinity(value)) return;
        sb.Append(value.ToString(format, Inv));
    }

    public void Add(long value)
    {
        Separator();
        sb.Append(value.ToString(Inv));
    }

    public void Add(bool value)
    {
        Separator();
        sb.Append(value ? '1' : '0');
    }

    public void Add(string value)
    {
        Separator();
        if (string.IsNullOrEmpty(value)) return;
        bool quote = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        if (!quote)
        {
            sb.Append(value);
            return;
        }
        sb.Append('"').Append(value.Replace("\"", "\"\"")).Append('"');
    }
}
