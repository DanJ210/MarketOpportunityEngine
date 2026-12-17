using MarketOpportunity.Domain;

namespace MarketOpportunity.UnitTests;

public sealed class HistoricalBarContractTests
{
    private static readonly DateOnly TradingDate = new(2026, 10, 22);
    private static readonly DateTimeOffset SessionOpen =
        new(2026, 10, 22, 13, 30, 0, TimeSpan.Zero);
    private static readonly HistoricalBarSourceProvenance Provenance =
        new("TestHistory", "sip-equivalent", "historical-rest", "raw", "historical-bar-normalization-v1");

    [Fact]
    public void Valid_bar_has_fixed_definition_interval_and_completion_boundary()
    {
        var bar = Bar(SessionOpen);

        Assert.Equal("AAPL", bar.Symbol);
        Assert.Equal(SessionOpen, bar.BarStartUtc);
        Assert.Equal(SessionOpen.AddMinutes(1), bar.BarEndUtc);
        Assert.Equal(bar.BarEndUtc, bar.IntervalCompletedAtUtc);
        Assert.Equal("historical-bar-normalization-v1", bar.NormalizationVersion);
        Assert.Equal("raw", bar.AdjustmentPolicy);
        Assert.False(bar.IsIntervalCompleteAt(bar.BarEndUtc.AddTicks(-1)));
        Assert.True(bar.IsIntervalCompleteAt(bar.BarEndUtc));
    }

    [Theory]
    [MemberData(nameof(InvalidOhlc))]
    public void Invalid_ohlc_is_rejected(
        decimal open,
        decimal high,
        decimal low,
        decimal close)
    {
        Assert.Throws<ArgumentException>(() =>
            Bar(SessionOpen, open, high, low, close));
    }

    [Fact]
    public void Decimal_values_and_optional_fields_are_preserved_exactly()
    {
        var bar = Bar(
            SessionOpen,
            100.1234567890123456789012345678m,
            101.0000000000000000000000000001m,
            99.0000000000000000000000000001m,
            100.5000000000000000000000000001m,
            123456789012345,
            4567,
            100.2222222222222222222222222222m);

        Assert.Equal(100.1234567890123456789012345678m, bar.Open);
        Assert.Equal(101.0000000000000000000000000001m, bar.High);
        Assert.Equal(99.0000000000000000000000000001m, bar.Low);
        Assert.Equal(100.5000000000000000000000000001m, bar.Close);
        Assert.Equal(123456789012345, bar.Volume);
        Assert.Equal(4567, bar.TradeCount);
        Assert.Equal(100.2222222222222222222222222222m, bar.Vwap);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    public void Non_one_minute_intervals_are_rejected(int seconds)
    {
        var end = SessionOpen.AddSeconds(seconds);

        var exception = Assert.Throws<ArgumentException>(() =>
            Bar(SessionOpen.AddSeconds(30), barEndUtc: end));

        Assert.Contains("one-minute", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Non_utc_interval_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            Bar(SessionOpen.ToOffset(TimeSpan.FromHours(-4))));
    }

    [Fact]
    public void Bar_identity_is_deterministic_and_excludes_no_non_material_transport_timing()
    {
        var first = Bar(SessionOpen);
        var replay = Bar(SessionOpen);

        Assert.Equal(first.BarId, replay.BarId);
        Assert.Equal(HistoricalBarIdentity.Create(first), first.BarId);
    }

    [Fact]
    public void Length_prefixed_identity_eliminates_the_known_delimiter_collision()
    {
        var firstProvenance = Provenance with { Provider = "A\u001fB", Feed = "C" };
        var secondProvenance = Provenance with { Provider = "A", Feed = "B\u001fC" };
        var first = Bar(SessionOpen, provenance: firstProvenance);
        var second = Bar(SessionOpen, provenance: secondProvenance);

        var firstEncoding = HistoricalBarIdentity.CreateCanonicalEncoding(first);
        var secondEncoding = HistoricalBarIdentity.CreateCanonicalEncoding(second);
        Assert.False(firstEncoding.AsSpan().SequenceEqual(secondEncoding));
        Assert.NotEqual(first.BarId, second.BarId);

        var result = HistoricalBarSession.Create(
            "AAPL",
            Session(1),
            firstProvenance,
            [first, second],
            SessionOpen.AddMinutes(1));

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, result.Completeness);
        Assert.Equal(1, result.ConflictingIntervalCount);
        Assert.Equal(0, result.DuplicateIntervalCount);
        Assert.Empty(result.Bars);
    }

    [Fact]
    public void Repeated_separators_and_unicode_preserve_unambiguous_string_boundaries()
    {
        var baseline = Bar(
            SessionOpen,
            provenance: Provenance with
            {
                Provider = "café",
                Feed = "\u001f\u001f",
                SourceKind = "archive"
            });
        var decomposedUnicode = Bar(
            SessionOpen,
            provenance: Provenance with
            {
                Provider = "cafe\u0301",
                Feed = "\u001f\u001f",
                SourceKind = "archive"
            });
        var repeatedSeparatorShift = Bar(
            SessionOpen,
            provenance: Provenance with
            {
                Provider = "café\u001f",
                Feed = "\u001f",
                SourceKind = "archive"
            });

        Assert.NotEqual(baseline.BarId, decomposedUnicode.BarId);
        Assert.NotEqual(baseline.BarId, repeatedSeparatorShift.BarId);
        Assert.False(
            HistoricalBarIdentity.CreateCanonicalEncoding(baseline)
                .AsSpan()
                .SequenceEqual(
                    HistoricalBarIdentity.CreateCanonicalEncoding(repeatedSeparatorShift)));
    }

    [Fact]
    public void Provenance_identity_is_ordinal_and_preserves_case_and_internal_whitespace()
    {
        var baseline = Bar(
            SessionOpen,
            provenance: Provenance with
            {
                Provider = "Provider Name",
                Feed = "Sip Feed"
            });
        var changedCase = Bar(
            SessionOpen,
            provenance: Provenance with
            {
                Provider = "provider Name",
                Feed = "Sip Feed"
            });
        var changedInternalSpace = Bar(
            SessionOpen,
            provenance: Provenance with
            {
                Provider = "Provider  Name",
                Feed = "Sip Feed"
            });

        Assert.NotEqual(baseline.BarId, changedCase.BarId);
        Assert.NotEqual(baseline.BarId, changedInternalSpace.BarId);
    }

    [Theory]
    [InlineData(" provider")]
    [InlineData("provider ")]
    [InlineData("\tprovider")]
    [InlineData("")]
    [InlineData("  ")]
    public void Provenance_rejects_empty_or_edge_whitespace(string provider)
    {
        Assert.Throws<ArgumentException>(() =>
            Bar(SessionOpen, provenance: Provenance with { Provider = provider }));
    }

    [Fact]
    public void Optional_null_presence_is_distinct_from_zero_presence()
    {
        var absentVolume = Bar(SessionOpen, volume: null);
        var zeroVolume = Bar(SessionOpen, volume: 0);
        var absentTradeCount = Bar(SessionOpen, tradeCount: null);
        var zeroTradeCount = Bar(SessionOpen, tradeCount: 0);
        var absentVwap = Bar(SessionOpen, vwap: null);
        var presentVwap = Bar(SessionOpen, vwap: 100.5m);

        Assert.NotEqual(absentVolume.BarId, zeroVolume.BarId);
        Assert.NotEqual(absentTradeCount.BarId, zeroTradeCount.BarId);
        Assert.NotEqual(absentVwap.BarId, presentVwap.BarId);
    }

    [Fact]
    public void Symbol_normalization_remains_narrow_while_other_scope_identifiers_are_exact()
    {
        var first = Bar(SessionOpen, symbol: "aapl", sessionId: "Exact Session");
        var replay = Bar(SessionOpen, symbol: "AAPL", sessionId: "Exact Session");
        var differentSessionCase = Bar(
            SessionOpen,
            symbol: "AAPL",
            sessionId: "exact session");

        Assert.Equal(first.BarId, replay.BarId);
        Assert.NotEqual(first.BarId, differentSessionCase.BarId);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("high")]
    [InlineData("low")]
    [InlineData("close")]
    [InlineData("provider")]
    [InlineData("feed")]
    [InlineData("source")]
    [InlineData("session")]
    [InlineData("interval")]
    [InlineData("volume")]
    [InlineData("trade-count")]
    [InlineData("vwap")]
    public void Material_identity_changes_produce_different_ids(string materialChange)
    {
        var baseline = Bar(SessionOpen);
        var changed = materialChange switch
        {
            "open" => Bar(SessionOpen, 101m),
            "high" => Bar(SessionOpen, high: 103m),
            "low" => Bar(SessionOpen, low: 98m),
            "close" => Bar(SessionOpen, close: 100.5m),
            "provider" => Bar(SessionOpen, provenance: Provenance with { Provider = "Other" }),
            "feed" => Bar(SessionOpen, provenance: Provenance with { Feed = "iex" }),
            "source" => Bar(SessionOpen, provenance: Provenance with { SourceKind = "archive" }),
            "session" => Bar(SessionOpen, sessionId: "other-session"),
            "interval" => Bar(SessionOpen.AddMinutes(1)),
            "volume" => Bar(SessionOpen, volume: 101),
            "trade-count" => Bar(SessionOpen, tradeCount: 11),
            "vwap" => Bar(SessionOpen, vwap: 101m),
            _ => throw new InvalidOperationException()
        };

        Assert.NotEqual(baseline.BarId, changed.BarId);
    }

    [Fact]
    public void Decimal_scale_does_not_change_canonical_numeric_identity()
    {
        var whole = Bar(SessionOpen, 100m, 102m, 99m, 101m);
        var scaled = Bar(SessionOpen, 100.00m, 102.000m, 99.0m, 101.0000m);

        Assert.Equal(whole.BarId, scaled.BarId);
    }

    [Fact]
    public void Identical_duplicate_is_deduplicated_deterministically()
    {
        var session = Session(2);
        var first = Bar(SessionOpen);
        var second = Bar(SessionOpen.AddMinutes(1));

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [second, first, first],
            session.CloseAtUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Available, result.Completeness);
        Assert.Equal(2, result.ObservedIntervalCount);
        Assert.Equal(1, result.DuplicateIntervalCount);
        Assert.Equal([first.BarId, second.BarId], result.Bars.Select(item => item.BarId));
    }

    [Fact]
    public void Conflicting_duplicate_invalidates_the_session_without_overwrite()
    {
        var session = Session(2);
        var conflict = Bar(SessionOpen, close: 102m);

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [Bar(SessionOpen), conflict, Bar(SessionOpen.AddMinutes(1))],
            session.CloseAtUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, result.Completeness);
        Assert.Equal(1, result.ConflictingIntervalCount);
        Assert.Empty(result.Bars);
        Assert.Contains("conflicting", result.CompletenessReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Same_interval_with_conflicting_material_provenance_is_counted_as_a_conflict()
    {
        var session = Session(1);
        var wrongProvenance = Bar(
            SessionOpen,
            provenance: Provenance with { SourceKind = "archive" });

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [wrongProvenance, Bar(SessionOpen)],
            session.CloseAtUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, result.Completeness);
        Assert.Equal(1, result.ConflictingIntervalCount);
        Assert.Empty(result.Bars);
    }

    [Fact]
    public void Future_conflicting_slot_is_excluded_before_duplicate_and_conflict_accounting()
    {
        var session = Session(2);
        var firstFuture = Bar(SessionOpen.AddMinutes(1), close: 101m);
        var secondFuture = Bar(SessionOpen.AddMinutes(1), close: 101.5m);

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [Bar(SessionOpen), secondFuture, firstFuture],
            SessionOpen.AddMinutes(1));

        Assert.Equal(HistoricalBarSessionCompleteness.Partial, result.Completeness);
        Assert.Single(result.Bars);
        Assert.Equal(2, result.FutureIntervalCount);
        Assert.Equal(0, result.ConflictingIntervalCount);
        Assert.Equal(0, result.DuplicateIntervalCount);
    }

    [Fact]
    public void Out_of_order_bars_are_ordered_by_interval_then_identity()
    {
        var session = Session(3);
        var bars = new[]
        {
            Bar(SessionOpen.AddMinutes(2)),
            Bar(SessionOpen),
            Bar(SessionOpen.AddMinutes(1))
        };

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            bars,
            session.CloseAtUtc);
        var replay = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            bars.Reverse(),
            session.CloseAtUtc);

        Assert.Equal(
            [SessionOpen, SessionOpen.AddMinutes(1), SessionOpen.AddMinutes(2)],
            result.Bars.Select(item => item.BarStartUtc));
        Assert.Equal(
            result.Bars.Select(item => item.BarId),
            replay.Bars.Select(item => item.BarId));
        Assert.Equal(result.Completeness, replay.Completeness);
        Assert.Equal(result.UnresolvedIntervalCount, replay.UnresolvedIntervalCount);
    }

    [Fact]
    public void Bar_outside_session_invalidates_the_result()
    {
        var session = Session(1);

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [Bar(SessionOpen.AddMinutes(-1))],
            session.CloseAtUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, result.Completeness);
        Assert.Empty(result.Bars);
    }

    [Fact]
    public void Bar_ending_at_session_close_is_eligible_but_bar_starting_at_close_is_rejected()
    {
        var session = Session(1);
        var endingAtClose = Bar(session.CloseAtUtc.AddMinutes(-1));
        var startingAtClose = Bar(session.CloseAtUtc);

        var eligible = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [endingAtClose],
            session.CloseAtUtc);
        var outside = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [startingAtClose],
            session.CloseAtUtc.AddMinutes(1));

        Assert.Equal(HistoricalBarSessionCompleteness.Available, eligible.Completeness);
        Assert.Equal([endingAtClose.BarId], eligible.Bars.Select(item => item.BarId));
        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, outside.Completeness);
        Assert.Empty(outside.Bars);
    }

    [Fact]
    public void Overlapping_non_aligned_bar_interval_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            Bar(
                SessionOpen.AddSeconds(30),
                barEndUtc: SessionOpen.AddMinutes(1).AddSeconds(30)));
    }

    [Fact]
    public void Missing_minute_is_partial_and_never_synthesized()
    {
        var session = Session(3);

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [Bar(SessionOpen), Bar(SessionOpen.AddMinutes(2))],
            session.CloseAtUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Partial, result.Completeness);
        Assert.Equal(3, result.ExpectedIntervalCount);
        Assert.Equal(2, result.ObservedIntervalCount);
        Assert.Equal(1, result.UnresolvedIntervalCount);
        Assert.Equal(2, result.Bars.Count);
        Assert.DoesNotContain(result.Bars, item => item.BarStartUtc == SessionOpen.AddMinutes(1));
        Assert.Contains("not no-trade", result.CompletenessReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void No_completed_observations_are_unavailable()
    {
        var result = HistoricalBarSession.Create(
            "AAPL",
            Session(1),
            Provenance,
            [],
            SessionOpen.AddDays(1));

        Assert.Equal(HistoricalBarSessionCompleteness.Unavailable, result.Completeness);
        Assert.Equal(1, result.UnresolvedIntervalCount);
        Assert.Null(result.LatestIntervalCompletedAtUtc);
    }

    [Fact]
    public void Complete_regular_session_uses_authoritative_normal_bounds()
    {
        var close = SessionOpen.AddMinutes(390);
        var session = SessionDefinition(close);
        var bars = Enumerable.Range(0, 390)
            .Select(index => Bar(SessionOpen.AddMinutes(index)))
            .ToArray();

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            bars,
            close);

        Assert.Equal(HistoricalBarSessionCompleteness.Available, result.Completeness);
        Assert.Equal(390, result.ExpectedIntervalCount);
        Assert.Equal(0, result.UnresolvedIntervalCount);
        Assert.Equal(close, result.LatestIntervalCompletedAtUtc);
        Assert.True(result.IsEventTimeCompleteAt(close));
    }

    [Fact]
    public void Early_close_derives_shorter_expected_interval_count()
    {
        var close = SessionOpen.AddMinutes(210);
        var session = SessionDefinition(close);
        var bars = Enumerable.Range(0, 210)
            .Select(index => Bar(SessionOpen.AddMinutes(index)))
            .ToArray();

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            bars,
            close);

        Assert.Equal(HistoricalBarSessionCompleteness.Available, result.Completeness);
        Assert.Equal(210, result.ExpectedIntervalCount);
        Assert.Equal(close, result.CloseAtUtc);
    }

    [Fact]
    public void Invalid_non_aligned_and_non_utc_session_bounds_are_rejected()
    {
        var nonAligned = SessionDefinition(SessionOpen.AddMinutes(1).AddSeconds(1));
        var nonUtc = new MarketSessionDefinition(
            "non-utc",
            TradingDate,
            SessionOpen.ToOffset(TimeSpan.FromHours(-4)),
            SessionOpen.AddMinutes(1).ToOffset(TimeSpan.FromHours(-4)),
            Provenance.Provider,
            Provenance.SourceKind,
            "authoritative-test-calendar",
            MarketSessionType.Regular,
            MarketSessionValidity.Valid);

        var alignedResult = HistoricalBarSession.Create(
            "AAPL",
            nonAligned,
            Provenance,
            [],
            SessionOpen.AddMinutes(2));
        var utcResult = HistoricalBarSession.Create(
            "AAPL",
            nonUtc,
            Provenance,
            [],
            SessionOpen.AddMinutes(2));

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, alignedResult.Completeness);
        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, utcResult.Completeness);
        Assert.Equal(0, alignedResult.ExpectedIntervalCount);
        Assert.Equal(0, utcResult.ExpectedIntervalCount);
    }

    [Theory]
    [InlineData(2026, 10, 24)]
    [InlineData(2026, 10, 25)]
    public void Non_calendar_session_is_invalid_instead_of_inventing_a_trading_interval(
        int year,
        int month,
        int day)
    {
        var date = new DateOnly(year, month, day);
        var invalidSession = new MarketSessionDefinition(
            $"invalid-{date:yyyy-MM-dd}",
            date,
            SessionOpen,
            SessionOpen.AddMinutes(1),
            Provenance.Provider,
            Provenance.SourceKind,
            "authoritative-test-calendar",
            MarketSessionType.Regular,
            MarketSessionValidity.Invalid);

        var result = HistoricalBarSession.Create(
            "AAPL",
            invalidSession,
            Provenance,
            [],
            SessionOpen.AddDays(1));

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, result.Completeness);
        Assert.Equal(0, result.ExpectedIntervalCount);
    }

    [Theory]
    [InlineData("provider")]
    [InlineData("feed")]
    [InlineData("source")]
    [InlineData("symbol")]
    [InlineData("date")]
    [InlineData("session")]
    public void Provenance_and_scope_mismatch_is_invalid(string mismatch)
    {
        var session = Session(1);
        var bar = mismatch switch
        {
            "provider" => Bar(SessionOpen, provenance: Provenance with { Provider = "Other" }),
            "feed" => Bar(SessionOpen, provenance: Provenance with { Feed = "iex" }),
            "source" => Bar(SessionOpen, provenance: Provenance with { SourceKind = "live-websocket" }),
            "symbol" => Bar(SessionOpen, symbol: "MSFT"),
            "date" => Bar(SessionOpen, tradingDate: TradingDate.AddDays(-1)),
            "session" => Bar(SessionOpen, sessionId: "other-session"),
            _ => throw new InvalidOperationException()
        };

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [bar],
            session.CloseAtUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, result.Completeness);
    }

    [Fact]
    public void Adjustment_and_normalization_are_fixed_material_definition_inputs()
    {
        Assert.Throws<ArgumentException>(() =>
            Bar(SessionOpen, provenance: Provenance with { AdjustmentPolicy = "adjusted" }));
        Assert.Throws<ArgumentException>(() =>
            Bar(SessionOpen, provenance: Provenance with { NormalizationVersion = "other" }));
    }

    [Fact]
    public void Bars_after_as_of_cannot_influence_an_earlier_session_result()
    {
        var session = Session(3);
        var early = Bar(SessionOpen);
        var future = new[]
        {
            Bar(SessionOpen.AddMinutes(1)),
            Bar(SessionOpen.AddMinutes(2))
        };

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            future.Prepend(early),
            early.BarEndUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Partial, result.Completeness);
        Assert.Equal([early.BarId], result.Bars.Select(item => item.BarId));
        Assert.Equal(2, result.FutureIntervalCount);
        Assert.Equal(2, result.UnresolvedIntervalCount);
        Assert.Equal(early.BarEndUtc, result.LatestIntervalCompletedAtUtc);
    }

    [Fact]
    public void Incomplete_bar_is_excluded_before_its_completion_boundary()
    {
        var session = Session(1);
        var bar = Bar(SessionOpen);

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [bar],
            bar.BarEndUtc.AddTicks(-1));

        Assert.Equal(HistoricalBarSessionCompleteness.Unavailable, result.Completeness);
        Assert.Empty(result.Bars);
        Assert.Equal(1, result.FutureIntervalCount);
        Assert.False(result.IsEventTimeCompleteAt(bar.BarEndUtc.AddTicks(-1)));
    }

    [Fact]
    public void Historical_evidence_availability_does_not_depend_on_retrieval_time()
    {
        var first = Bar(SessionOpen);
        var replay = Bar(SessionOpen);
        var session = Session(1);
        var firstResult = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [first],
            session.CloseAtUtc);
        var replayResult = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            [replay],
            session.CloseAtUtc.AddHours(8));

        Assert.Equal(first.BarId, replay.BarId);
        Assert.Equal(
            firstResult.LatestIntervalCompletedAtUtc,
            replayResult.LatestIntervalCompletedAtUtc);
        Assert.Equal(firstResult.Completeness, replayResult.Completeness);
    }

    [Fact]
    public void Interval_completion_does_not_assert_provider_publication_or_finality()
    {
        var bar = Bar(SessionOpen);
        var result = HistoricalBarSession.Create(
            "AAPL",
            Session(1),
            Provenance,
            [bar],
            SessionOpen.AddMinutes(1));
        var propertyNames = typeof(CanonicalHistoricalBar)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.Equal(bar.BarEndUtc, bar.IntervalCompletedAtUtc);
        Assert.Equal(
            result.LatestIntervalCompletedAtUtc,
            bar.IntervalCompletedAtUtc);
        Assert.DoesNotContain("EvidenceKnownAtUtc", propertyNames);
        Assert.DoesNotContain("ObservedAvailableAtUtc", propertyNames);
        Assert.DoesNotContain("ProviderFinality", propertyNames);
    }

    [Fact]
    public void Oversized_input_fails_explicitly_without_silent_truncation()
    {
        var session = Session(1);
        var bar = Bar(SessionOpen);
        var maximum =
            HistoricalBarDefinitions.MaximumInputObservationsPerExpectedInterval;
        var observations = Enumerable.Repeat(bar, maximum + 1);

        var result = HistoricalBarSession.Create(
            "AAPL",
            session,
            Provenance,
            observations,
            session.CloseAtUtc);

        Assert.Equal(HistoricalBarSessionCompleteness.Invalid, result.Completeness);
        Assert.Empty(result.Bars);
        Assert.Equal(maximum - 1, result.DuplicateIntervalCount);
        Assert.Contains(
            $"bounded maximum of {maximum}",
            result.CompletenessReason,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Version_2_future_definitions_are_reserved_but_not_implemented()
    {
        Assert.Equal("historical-bar-swing-v1", HistoricalBarDefinitions.SwingVersion);
        Assert.Equal("multi-session-structure-v2", HistoricalBarDefinitions.MultiSessionStructureVersion);
    }

    public static TheoryData<decimal, decimal, decimal, decimal> InvalidOhlc() =>
        new()
        {
            { 0m, 1m, 0.5m, 0.8m },
            { 1m, 0m, 0.5m, 0.8m },
            { 1m, 1m, 0m, 0.8m },
            { 1m, 1m, 0.5m, 0m },
            { 2m, 1.9m, 1m, 1.5m },
            { 2m, 2.5m, 1m, 2.6m },
            { 2m, 2.5m, 2.1m, 2m },
            { 1.5m, 2m, 1.6m, 1.2m }
        };

    private static MarketSessionDefinition SessionDefinition(DateTimeOffset close) =>
        new(
            "test-2026-10-22",
            TradingDate,
            SessionOpen,
            close,
            Provenance.Provider,
            "market-calendar-rest",
            "authoritative-test-calendar-v1",
            MarketSessionType.Regular,
            MarketSessionValidity.Valid);

    private static MarketSessionDefinition Session(int minutes) =>
        SessionDefinition(SessionOpen.AddMinutes(minutes));

    private static CanonicalHistoricalBar Bar(
        DateTimeOffset start,
        decimal open = 100m,
        decimal high = 102m,
        decimal low = 99m,
        decimal close = 101m,
        long? volume = 100,
        int? tradeCount = 10,
        decimal? vwap = 100.5m,
        HistoricalBarSourceProvenance? provenance = null,
        DateTimeOffset? barEndUtc = null,
        string symbol = "AAPL",
        string sessionId = "test-2026-10-22",
        DateOnly? tradingDate = null) =>
        new(
            symbol,
            sessionId,
            tradingDate ?? TradingDate,
            start,
            barEndUtc ?? start.AddMinutes(1),
            open,
            high,
            low,
            close,
            volume,
            tradeCount,
            vwap,
            provenance ?? Provenance);
}
