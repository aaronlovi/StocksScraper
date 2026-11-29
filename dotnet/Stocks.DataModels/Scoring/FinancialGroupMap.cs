using System;
using InnoAndLogic.Scoring.Rules.Common;

namespace Stocks.DataModels.Scoring;

/// <summary>
/// EDGAR's SIC → financial group map for the shared scoring core (Shared Scoring LLD 14.2, E5b): the decided prototype's
/// map (<c>snapshots/m15/proto/v5q26r3.py</c>), with Q-26 (6199 lender; 6211 brokers stay ordinary). Any other code, or
/// none, is the ordinary scorecard. The lists are the only copy: SQL filters bind them (E6a).
/// </summary>
public static class FinancialGroupMap {
    /// <summary>Banks: national, state and other commercial banks (6021, 6022, 6029); savings institutions (6035, 6036).</summary>
    public static readonly int[] BankSics = [6021, 6022, 6029, 6035, 6036];

    /// <summary>
    /// Lenders other than banks: federal credit agencies (6111), personal credit (6141), business credit (6153, 6159),
    /// mortgage bankers and loan brokers (6162, 6163), finance lessors (6172) and finance services (6199, Q-26).
    /// </summary>
    public static readonly int[] LenderSics = [6111, 6141, 6153, 6159, 6162, 6163, 6172, 6199];

    /// <summary>Insurers: life (6311), accident and health (6321), fire, marine and casualty (6331), surety (6351), title (6361), other carriers (6399).</summary>
    public static readonly int[] InsurerSics = [6311, 6321, 6331, 6351, 6361, 6399];

    /// <summary>Investment companies: asset-backed issuers (6189), commodity contract dealers (6221), other investors (6799).</summary>
    public static readonly int[] InvestmentSics = [6189, 6221, 6799];

    /// <summary>Every mapped code, banks first; what the reports' financials filter binds in SQL.</summary>
    public static readonly int[] AllSics = ConcatAll(BankSics, LenderSics, InsurerSics, InvestmentSics);

    /// <summary>
    /// Whether a company is a financial: its SIC maps to a group, so it is scored on a financial scorecard. The reports'
    /// badges and financials filter and the backtest's use this (E6a), so they match the scorecard used.
    /// </summary>
    public static bool IsFinancial(int? sicCode) => ForSic(sicCode) != FinancialGroup.None;

    /// <summary>The financial group of a SIC code; <see cref="FinancialGroup.None"/> when it isn't mapped or is null.</summary>
    public static FinancialGroup ForSic(int? sicCode) {
        if (sicCode is not int sic)
            return FinancialGroup.None;
        if (Contains(BankSics, sic))
            return FinancialGroup.Bank;
        if (Contains(LenderSics, sic))
            return FinancialGroup.Lender;
        if (Contains(InsurerSics, sic))
            return FinancialGroup.Insurer;
        if (Contains(InvestmentSics, sic))
            return FinancialGroup.Investment;
        return FinancialGroup.None;
    }

    /// <summary>
    /// Q-16: whether economic earnings leave out the change in AOCI. True for US GAAP banks, lenders and insurers, whose
    /// AOCI is mostly securities marks; EDGAR's filers are all US GAAP (the prototype's <c>aoci_rule</c>).
    /// </summary>
    public static bool ExcludesAoci(FinancialGroup group) =>
        group is FinancialGroup.Bank or FinancialGroup.Lender or FinancialGroup.Insurer;

    private static bool Contains(int[] codes, int sic) => Array.IndexOf(codes, sic) >= 0;

    private static int[] ConcatAll(params int[][] lists) {
        int count = 0;
        foreach (int[] list in lists)
            count += list.Length;
        var all = new int[count];
        int offset = 0;
        foreach (int[] list in lists) {
            list.CopyTo(all, offset);
            offset += list.Length;
        }
        return all;
    }
}
