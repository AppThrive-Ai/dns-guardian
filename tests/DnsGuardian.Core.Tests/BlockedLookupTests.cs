using DnsGuardian.Core.BlockedLookups;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The parts of "notifications when Quad9 blocks a name" that need no Windows: writing the
/// follow-up question, reading its answer, the rule for "blocked", names, the cache, the
/// limits, and the watcher that ties them together. The rules these tests protect:
/// nothing is announced on a guess; a malformed answer never throws; text from the
/// network is cleaned before it is shown; and every structure stays bounded.
/// </summary>
public sealed class BlockedLookupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

    // Answers recorded on 2026-12-11 through Windows' DnsQueryRaw, over DNS over HTTPS,
    // from Quad9's blocking service, to questions with transaction identifier 0x1234.
    private const string BlockedAnswer = "1234810300010000000000010b69736974626c6f636b6564036f7267000001000100002904d0000000000006000f00020011";
    private const string NoSuchNameAnswer = "1234818300010000000100011b646e73677561726469616e2d746573742d72617771756572792d34036f72670000010001c0280006000100000e10003b0476306e30067069722d6e73c0280a686f73746d617374657206646f6e75747305656d61696c006b1cacc300001c20000003840012750000000e100000290200000000000030000f002c001d526573756c742066726f6d206e6567617469766520636163686520666f7220656e74697265206e616d65";
    private const string ExistingNameAnswer = "123481800001000100000001057175616439036e65740000010001c00c00010001000001dc0004c3b0ff8a0000290200000000000000";

    // The same test name from Quad9's service without blocking: an ordinary address.
    private const string NotBlockedByUnfilteredService = "b6e0818000010001000000010b69736974626c6f636b6564036f72670000010001c00c0001000100000df600044ad0ec7c0000290200000000000000";

    [Fact]
    public void TheFollowUpQuestion_IsOneQuestionWithRecursionDesired_AndAnEmptyOptRecord()
    {
        byte[] query = DnsWireMessage.EncodeQuery("isitblocked.org", queryType: 1, transactionId: 0x1234);

        Assert.Equal(
            "12340100000100000000000" + "1" + "0b69736974626c6f636b6564036f72670000010001" + "0000290" + "4d0000000000000",
            Convert.ToHexString(query).ToLowerInvariant());
    }

    [Theory]
    [InlineData("")]
    [InlineData("two..dots.example")]
    [InlineData("bücher.example")]
    public void AQuestion_CannotBeWrittenForANameThatIsNotAsciiLabels(string name)
    {
        Assert.Throws<ArgumentException>(() => DnsWireMessage.EncodeQuery(name, 1, 1));
        Assert.Throws<ArgumentException>(() => DnsWireMessage.EncodeQuery(new string('a', 64) + ".example", 1, 1));
    }

    [Fact]
    public void ABlockedAnswer_IsNoSuchName_WithExtendedDnsError17_AndIsClassifiedAsBlocked()
    {
        DnsWireResponse response = DnsWireMessage.TryParseResponse(Convert.FromHexString(BlockedAnswer))!;

        Assert.Equal(0x1234, response.TransactionId);
        Assert.True(response.IsResponse);
        Assert.Equal(3, response.ResponseCode);
        Assert.False(response.IsRecursionAvailable);
        Assert.Equal(0, response.AuthorityCount);
        Assert.True(response.HasOptRecord);
        Assert.Equal(new ExtendedDnsError(17, string.Empty), Assert.Single(response.ExtendedErrors));
        Assert.Equal(new BlockClassification(BlockVerdict.BlockedByQuad9, string.Empty), Quad9BlockClassifier.Classify(response));
    }

    [Fact]
    public void AnOrdinaryNoSuchName_WithAnotherExtendedError_IsNotBlocked()
    {
        DnsWireResponse response = DnsWireMessage.TryParseResponse(Convert.FromHexString(NoSuchNameAnswer))!;

        Assert.Equal(3, response.ResponseCode);
        Assert.True(response.IsRecursionAvailable);
        Assert.Equal(1, response.AuthorityCount);
        Assert.Equal(new ExtendedDnsError(29, "Result from negative cache for entire name"), Assert.Single(response.ExtendedErrors));
        Assert.Equal(BlockClassification.NotBlocked, Quad9BlockClassifier.Classify(response));
    }

    [Fact]
    public void AnAnswerWithAnAddress_IsNotBlocked_FromEitherService()
    {
        foreach (string answer in (string[])[ExistingNameAnswer, NotBlockedByUnfilteredService])
        {
            DnsWireResponse response = DnsWireMessage.TryParseResponse(Convert.FromHexString(answer))!;
            Assert.Equal(0, response.ResponseCode);
            Assert.Equal(1, response.AnswerCount);
            Assert.Empty(response.ExtendedErrors);
            Assert.Equal(BlockClassification.NotBlocked, Quad9BlockClassifier.Classify(response));
        }
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(16, true)]
    [InlineData(17, true)]
    [InlineData(18, false)] // Prohibited: the resolver refuses this client, not this name
    [InlineData(29, false)]
    [InlineData(0, false)]
    public void OnlyTheThreePolicyCodes_OnNoSuchName_MeanBlocked(int infoCode, bool isBlocked)
    {
        DnsWireResponse noSuchName = new(1, IsResponse: true, ResponseCode: 3, IsRecursionAvailable: false, 0, 0, HasOptRecord: true, [new ExtendedDnsError((ushort)infoCode, "why")]);

        Assert.Equal(isBlocked, Quad9BlockClassifier.Classify(noSuchName).Verdict == BlockVerdict.BlockedByQuad9);

        // The same error on any other response code is never a block: no data (0 with no
        // answer), a server failure (2), a refusal (5).
        foreach (int responseCode in (int[])[0, 2, 5])
        {
            Assert.Equal(BlockClassification.NotBlocked, Quad9BlockClassifier.Classify(noSuchName with { ResponseCode = responseCode }));
        }

        // Nor a query that pretends to be an answer, nor no answer at all.
        Assert.Equal(BlockClassification.NotBlocked, Quad9BlockClassifier.Classify(noSuchName with { IsResponse = false }));
        Assert.Equal(BlockClassification.NotBlocked, Quad9BlockClassifier.Classify(null));
    }

    [Fact]
    public void NoSuchName_WithoutAnOptRecord_IsNotBlocked()
    {
        // The blocked answer with its OPT record cut off and the additional count set to zero.
        byte[] withoutOpt = Convert.FromHexString(BlockedAnswer)[..33];
        withoutOpt[11] = 0;
        DnsWireResponse response = DnsWireMessage.TryParseResponse(withoutOpt)!;

        Assert.False(response.HasOptRecord);
        Assert.Equal(BlockClassification.NotBlocked, Quad9BlockClassifier.Classify(response));
    }

    [Fact]
    public void AMalformedAnswer_IsReadAsNothing_AndNeverThrows()
    {
        byte[] blocked = Convert.FromHexString(BlockedAnswer);

        // Every shorter prefix of a real answer: cut in the header, the question, the
        // record, the option.
        for (int length = 0; length < blocked.Length; length++)
        {
            Assert.Null(DnsWireMessage.TryParseResponse(blocked.AsSpan(0, length)));
        }

        // An Extended DNS Error option that says it is one byte long: too short for its code.
        byte[] shortOption = (byte[])blocked.Clone();
        shortOption[^7] = 0x05; shortOption[^3] = 0x01;
        Assert.Null(DnsWireMessage.TryParseResponse(shortOption.AsSpan(0, shortOption.Length - 1)));

        // An option whose length runs past the record.
        byte[] longOption = (byte[])blocked.Clone();
        longOption[^3] = 0x40;
        Assert.Null(DnsWireMessage.TryParseResponse(longOption));

        // A record count that promises records that are not there, and a label with a reserved length.
        byte[] tooManyRecords = (byte[])blocked.Clone();
        tooManyRecords[7] = 9;
        Assert.Null(DnsWireMessage.TryParseResponse(tooManyRecords));
        byte[] reservedLabel = (byte[])blocked.Clone();
        reservedLabel[12] = 0x80;
        Assert.Null(DnsWireMessage.TryParseResponse(reservedLabel));

        // Arbitrary bytes.
        Random random = new(17);
        byte[] noise = new byte[300];
        for (int round = 0; round < 2000; round++)
        {
            random.NextBytes(noise);
            _ = DnsWireMessage.TryParseResponse(noise.AsSpan(0, random.Next(noise.Length)));
        }
    }

    [Fact]
    public void ExtraText_IsReadAsUtf8_AndCutWhileReading()
    {
        // The blocked answer with 600 bytes of text added to its error.
        byte[] blocked = Convert.FromHexString(BlockedAnswer);
        byte[] text = new byte[600];
        Array.Fill(text, (byte)'x');
        byte[] withText = [.. blocked, .. text];
        int optionLength = 2 + text.Length, dataLength = 4 + optionLength;
        withText[blocked.Length - 8] = (byte)(dataLength >> 8); withText[blocked.Length - 7] = (byte)dataLength;
        withText[blocked.Length - 4] = (byte)(optionLength >> 8); withText[blocked.Length - 3] = (byte)optionLength;

        ExtendedDnsError error = Assert.Single(DnsWireMessage.TryParseResponse(withText)!.ExtendedErrors);
        Assert.Equal(17, error.InfoCode);
        Assert.Equal(512, error.ExtraText.Length);
    }

    [Theory]
    [InlineData("IsItBlocked.ORG.", "isitblocked.org")]
    [InlineData("  www.example.com ", "www.example.com")]
    [InlineData("bücher.example", "xn--bcher-kva.example")]
    [InlineData("_dmarc.example.com", "_dmarc.example.com")]
    public void AName_IsBroughtIntoOneForm(string observed, string expected)
    {
        Assert.True(LookupName.TryNormalize(observed, out string normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("printer")]            // a single label: a name of the local network
    [InlineData("192.168.1.1")]        // an address typed as a name
    [InlineData("two..dots.example")]
    [InlineData("bad name.example")]
    [InlineData("semi;colon.example")]
    [InlineData("line\nbreak.example")]
    public void TextThatIsNotAPublicDnsName_IsRefused(string? observed)
    {
        Assert.False(LookupName.TryNormalize(observed, out _));
        Assert.False(LookupName.TryNormalize(new string('a', 64) + ".example", out _));
        Assert.False(LookupName.TryNormalize(string.Join('.', Enumerable.Repeat("abcdefgh", 40)), out _));
    }

    [Fact]
    public void ASearchSuffixWindowsAppended_IsTakenAway_ButALocalNameIsLeftAlone()
    {
        string[] suffixes = ["lan", ".Corp.Example.", " "];

        Assert.Equal("bad.example", LookupName.RemoveSearchSuffix("bad.example.lan", suffixes));
        Assert.Equal("bad.example", LookupName.RemoveSearchSuffix("bad.example.corp.example", suffixes));
        Assert.Equal("bad.example", LookupName.RemoveSearchSuffix("bad.example", suffixes));

        // What would be left is a single label: this is a name of the local network.
        Assert.Equal("www.lan", LookupName.RemoveSearchSuffix("www.lan", suffixes));
        Assert.Equal("corp.example", LookupName.RemoveSearchSuffix("corp.example", suffixes));

        // Only a whole label matches.
        Assert.Equal("bad.examplelan", LookupName.RemoveSearchSuffix("bad.examplelan", suffixes));
    }

    [Theory]
    [InlineData("Malware (threat list: example)", "Malware (threat list: example)")]
    [InlineData("  two\r\nlines\tand   spaces ", "two lines and spaces")]
    [InlineData("bell\u0007 and null\0 gone", "bell and null gone")]
    [InlineData("right‮to left​ hidden", "rightto left hidden")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void TextFromTheNetwork_IsOneCleanLine(string? received, string expected)
    {
        Assert.Equal(expected, ExtraTextSanitizer.Sanitize(received));
    }

    [Fact]
    public void TextFromTheNetwork_IsCutToItsLimit_WithoutSplittingACharacter()
    {
        Assert.Equal(ExtraTextSanitizer.MaximumLength, ExtraTextSanitizer.Sanitize(new string('x', 5000)).Length);

        // 119 letters and then a character of two code units: it does not fit and is left out whole.
        string cut = ExtraTextSanitizer.Sanitize(new string('x', 119) + "\U0001F512" + "tail");
        Assert.Equal(new string('x', 119), cut);
    }

    [Fact]
    public void TheVerdictCache_ForgetsAfterItsLifetime_AndStaysWithinItsSize()
    {
        BlockVerdictCache cache = new(maximumEntryCount: 3, lifetime: TimeSpan.FromMinutes(5));
        BlockClassification blocked = new(BlockVerdict.BlockedByQuad9, string.Empty);

        cache.Remember("a.example", blocked, Now);
        Assert.Equal(blocked, cache.Find("a.example", Now.AddMinutes(4)));
        Assert.Null(cache.Find("a.example", Now.AddMinutes(5)));
        Assert.Equal(0, cache.Count);

        // A clock set back does not make an entry live for ever.
        cache.Remember("a.example", blocked, Now);
        Assert.Null(cache.Find("a.example", Now.AddHours(-1)));

        for (int index = 0; index < 10; index++)
        {
            cache.Remember($"n{index}.example", BlockClassification.NotBlocked, Now.AddSeconds(index));
        }

        Assert.Equal(3, cache.Count);
        Assert.Null(cache.Find("n6.example", Now.AddSeconds(10)));
        Assert.NotNull(cache.Find("n9.example", Now.AddSeconds(10)));

        cache.Clear();
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void RepeatsOfOneName_AreOneNotificationWhoseCountRises_UntilTheWindowEnds()
    {
        BlockNotificationLimiter limiter = new(TimeSpan.FromMinutes(10), maximumNewPerMinute: 3, maximumNamesTracked: 10);

        Assert.Equal(new BlockNotificationDecision(BlockAnnouncement.ShowNew, 1, Now), limiter.Record("bad.example", Now));
        Assert.Equal(new BlockNotificationDecision(BlockAnnouncement.UpdateCountQuietly, 2, Now), limiter.Record("bad.example", Now.AddSeconds(1)));
        Assert.Equal(new BlockNotificationDecision(BlockAnnouncement.UpdateCountQuietly, 3, Now), limiter.Record("bad.example", Now.AddMinutes(9)));

        DateTimeOffset later = Now.AddMinutes(10);
        Assert.Equal(new BlockNotificationDecision(BlockAnnouncement.ShowNew, 1, later), limiter.Record("bad.example", later));
    }

    [Fact]
    public void NoMoreThanAFewNewNotificationsAMinute_AndTheRestAreStillCounted()
    {
        BlockNotificationLimiter limiter = new(TimeSpan.FromMinutes(10), maximumNewPerMinute: 3, maximumNamesTracked: 4);

        for (int index = 0; index < 3; index++)
        {
            Assert.Equal(BlockAnnouncement.ShowNew, limiter.Record($"ad{index}.example", Now.AddSeconds(index)).Announcement);
        }

        Assert.Equal(new BlockNotificationDecision(BlockAnnouncement.Suppressed, 1, Now.AddSeconds(3)), limiter.Record("ad3.example", Now.AddSeconds(3)));

        // A repeat of a name that was held back is shown once there is room again, with its count.
        Assert.Equal(new BlockNotificationDecision(BlockAnnouncement.ShowNew, 2, Now.AddSeconds(3)), limiter.Record("ad3.example", Now.AddSeconds(61)));

        // Bounded: with four names tracked, a fifth pushes out the oldest, which then counts from one again.
        limiter.Record("ad4.example", Now.AddSeconds(200));
        Assert.Equal(1, limiter.Record("ad0.example", Now.AddSeconds(201)).TimesBlocked);
    }

    [Fact]
    public async Task ABlockedName_IsConfirmedByOneFollowUpQuestion_AndRepeatsAskNothingMore()
    {
        RecordedAnswers answers = new() { ["isitblocked.org"] = BlockedAnswer };
        BlockedLookupWatcher watcher = CreateWatcher(answers);

        ConfirmedBlock block = (await watcher.HandleAsync(new FailedLookup(Now, "IsItBlocked.org.", 1, ProcessId: 500), Now, CancellationToken.None))!;

        Assert.Equal("isitblocked.org", block.Name);
        Assert.Equal(string.Empty, block.Quad9Text);
        Assert.Equal(BlockAnnouncement.ShowNew, block.Decision.Announcement);

        // The IPv6 lookup of the same name a moment later, and the same name with a search suffix.
        ConfirmedBlock again = (await watcher.HandleAsync(new FailedLookup(Now, "isitblocked.org", 28, 500), Now.AddSeconds(1), CancellationToken.None))!;
        ConfirmedBlock withSuffix = (await watcher.HandleAsync(new FailedLookup(Now, "isitblocked.org.lan", 1, 500), Now.AddSeconds(2), CancellationToken.None))!;

        Assert.Equal(BlockAnnouncement.UpdateCountQuietly, again.Decision.Announcement);
        Assert.Equal(3, withSuffix.Decision.TimesBlocked);
        Assert.Equal(1, watcher.FollowUpQuestionsSent);
        Assert.Equal(["isitblocked.org type 1"], answers.Asked);
    }

    [Fact]
    public async Task ANameThatDoesNotExist_IsNeverAnnounced_AndIsAskedAboutOncePerWindow()
    {
        RecordedAnswers answers = new() { ["typo.example"] = NoSuchNameAnswer };
        BlockedLookupWatcher watcher = CreateWatcher(answers);

        Assert.Null(await watcher.HandleAsync(new FailedLookup(Now, "typo.example", 1, 500), Now, CancellationToken.None));
        Assert.Null(await watcher.HandleAsync(new FailedLookup(Now, "typo.example", 1, 500), Now.AddMinutes(4), CancellationToken.None));
        Assert.Equal(1, watcher.FollowUpQuestionsSent);

        Assert.Null(await watcher.HandleAsync(new FailedLookup(Now, "typo.example", 1, 500), Now.AddMinutes(5), CancellationToken.None));
        Assert.Equal(2, watcher.FollowUpQuestionsSent);
    }

    [Fact]
    public async Task NoAnswer_AMalformedAnswer_OrAnAnswerToAnotherQuestion_IsNotABlock()
    {
        // No entry: the follow-up returns null, as on a timeout.
        BlockedLookupWatcher silent = CreateWatcher(new RecordedAnswers());
        Assert.Null(await silent.HandleAsync(new FailedLookup(Now, "quiet.example", 1, 500), Now, CancellationToken.None));

        BlockedLookupWatcher malformed = CreateWatcher(new RecordedAnswers { ["broken.example"] = "1234" });
        Assert.Null(await malformed.HandleAsync(new FailedLookup(Now, "broken.example", 1, 500), Now, CancellationToken.None));

        // A blocked answer that carries another transaction identifier than the question.
        BlockedLookupWatcher mismatched = CreateWatcher(new RecordedAnswers { KeepsRecordedTransactionId = true, ["other.example"] = BlockedAnswer });
        Assert.Null(await mismatched.HandleAsync(new FailedLookup(Now, "other.example", 1, 500), Now, CancellationToken.None));
    }

    [Fact]
    public async Task DnsGuardiansOwnLookups_AndTextThatIsNoName_LeadToNoQuestion()
    {
        RecordedAnswers answers = new() { ["isitblocked.org"] = BlockedAnswer };
        BlockedLookupWatcher watcher = CreateWatcher(answers);

        // Process 4242 is DNS Guardian itself: its follow-up question is such a lookup.
        Assert.Null(await watcher.HandleAsync(new FailedLookup(Now, "isitblocked.org", 1, ProcessId: 4242), Now, CancellationToken.None));
        Assert.Null(await watcher.HandleAsync(new FailedLookup(Now, "printer", 1, 500), Now, CancellationToken.None));
        Assert.Null(await watcher.HandleAsync(new FailedLookup(Now, "bad name; rm -rf.example", 1, 500), Now, CancellationToken.None));

        Assert.Equal(0, watcher.FollowUpQuestionsSent);
        Assert.Empty(answers.Asked);
    }

    [Fact]
    public async Task Quad9sText_IsCleanedBeforeItLeavesTheWatcher_AndAnOddQueryTypeFallsBackToAnAddress()
    {
        // The blocked answer with the text "Malware\r\n<b>x</b>" in its error.
        byte[] text = System.Text.Encoding.UTF8.GetBytes("Malware\r\n‮x");
        byte[] blocked = Convert.FromHexString(BlockedAnswer);
        byte[] withText = [.. blocked, .. text];
        withText[blocked.Length - 7] = (byte)(6 + text.Length);
        withText[blocked.Length - 3] = (byte)(2 + text.Length);
        RecordedAnswers answers = new() { ["isitblocked.org"] = Convert.ToHexString(withText) };
        BlockedLookupWatcher watcher = CreateWatcher(answers);

        ConfirmedBlock block = (await watcher.HandleAsync(new FailedLookup(Now, "isitblocked.org", QueryType: 70000, 500), Now, CancellationToken.None))!;

        Assert.Equal("Malware x", block.Quad9Text);
        Assert.Equal(["isitblocked.org type 1"], answers.Asked);
    }

    [Fact]
    public async Task Clear_ForgetsEveryName()
    {
        RecordedAnswers answers = new() { ["isitblocked.org"] = BlockedAnswer };
        BlockedLookupWatcher watcher = CreateWatcher(answers);
        await watcher.HandleAsync(new FailedLookup(Now, "isitblocked.org", 1, 500), Now, CancellationToken.None);

        watcher.Clear();
        ConfirmedBlock afterClear = (await watcher.HandleAsync(new FailedLookup(Now, "isitblocked.org", 1, 500), Now.AddSeconds(5), CancellationToken.None))!;

        Assert.Equal(2, watcher.FollowUpQuestionsSent);
        Assert.Equal(new BlockNotificationDecision(BlockAnnouncement.ShowNew, 1, Now.AddSeconds(5)), afterClear.Decision);
    }

    private static BlockedLookupWatcher CreateWatcher(RecordedAnswers answers)
    {
        return new BlockedLookupWatcher(answers, () => ["lan"], new HashSet<uint> { 4242 }, BlockedLookupWatcherLimits.Default);
    }

    /// <summary>Answers each question from a table of recorded answers, with the question's own transaction identifier.</summary>
    private sealed class RecordedAnswers : Dictionary<string, string>, IBlockFollowUpQuery
    {
        public List<string> Asked { get; } = [];

        public bool KeepsRecordedTransactionId { get; init; }

        public Task<byte[]?> AskAsync(byte[] query, CancellationToken cancellationToken)
        {
            // Read the name back out of the question: labels from byte 12 to the zero byte.
            List<string> labels = [];
            int position = 12;
            while (query[position] != 0)
            {
                labels.Add(System.Text.Encoding.ASCII.GetString(query, position + 1, query[position]));
                position += 1 + query[position];
            }

            string name = string.Join('.', labels);
            Asked.Add($"{name} type {(query[position + 1] << 8) | query[position + 2]}");
            if (!TryGetValue(name, out string? recorded))
            {
                return Task.FromResult<byte[]?>(null);
            }

            byte[] answer = Convert.FromHexString(recorded);
            if (!KeepsRecordedTransactionId && answer.Length >= 2)
            {
                answer[0] = query[0];
                answer[1] = query[1];
            }
            else if (answer.Length >= 2)
            {
                answer[0] = (byte)~query[0];
            }

            return Task.FromResult<byte[]?>(answer);
        }
    }
}
