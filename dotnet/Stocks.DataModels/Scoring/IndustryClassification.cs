namespace Stocks.DataModels.Scoring;

/// <summary>
/// SEC Standard Industrial Classification helpers. Which SIC codes are financial, and on which scorecard, is
/// <see cref="FinancialGroupMap"/>'s (E5b, E6a); the old 6000-6499 range and E5's financing-total NCF are retired (E6b).
/// </summary>
public static class IndustryClassification {
    /// <summary>Parses a SIC string of 1-4 digits (surrounding spaces allowed); anything else is null.</summary>
    public static int? ParseSic(string? raw) {
        if (raw is null)
            return null;
        string trimmed = raw.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 4)
            return null;
        int value = 0;
        foreach (char ch in trimmed) {
            if (ch < '0' || ch > '9')
                return null;
            value = (value * 10) + (ch - '0');
        }
        return value;
    }
}
