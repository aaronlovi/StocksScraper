using System;
using System.Collections.Generic;
using Npgsql;
using NpgsqlTypes;
using Scorecard = InnoAndLogic.Scoring.Rules.Common.Scorecard;

namespace Stocks.Persistence.Database.Statements;

/// <summary>
/// SQL for the value score list's scorecard filter (E11b): the stored check string's first letter, the core's
/// <c>ScoreEncoding</c> letter, bound as a parameter. Legacy 15-letter strings start with P, F or N and match none.
/// </summary>
internal static class ScorecardFilterSql {
    internal const string Predicate = "left(s.check_results, 1) = @scorecard_letter";

    /// <summary>The scorecard's letter in the core's encoding (a test holds the two together).</summary>
    internal static string Letter(Scorecard scorecard) => scorecard switch {
        Scorecard.Ordinary => "O",
        Scorecard.Bank => "B",
        Scorecard.Lender => "L",
        Scorecard.Insurer => "I",
        Scorecard.Investment => "V",
        _ => throw new ArgumentOutOfRangeException(nameof(scorecard), scorecard, "Unknown scorecard."),
    };

    internal static void AddParameter(List<NpgsqlParameter> parameters, Scorecard scorecard) =>
        parameters.Add(new NpgsqlParameter<string>("scorecard_letter", Letter(scorecard)) { NpgsqlDbType = NpgsqlDbType.Char });
}
