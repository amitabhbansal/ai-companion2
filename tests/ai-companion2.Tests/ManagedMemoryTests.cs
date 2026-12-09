using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public class ManagedMemoryTests
{
    [Fact]
    public async Task OptedOutExtraction_HidesProfileCandidatesAndStillCreatesConversationTopics()
    {
        await using var f = await Fixture.Create();
        var first = await f.Message("Call me Robin. I prefer Hinglish.");
        await f.Extract(first, [f.Op(first, "preferred_name", "User's preferred name is Robin.", profile: true),
            f.Op(first, "language", "User prefers Hinglish.", profile: true)]);
        var chat = await f.NewConversation();
        var turn = await f.Message("Call me Casey. I prefer German. My Delta appointment is Tuesday.",
            consent: false, conversationId: chat.Id);
        await f.Extract(turn, [f.Op(turn, "local_name", "User's preferred name in this chat is Casey."),
            f.Op(turn, "local_language", "User prefers German in this chat."),
            f.Op(turn, "delta", "User has a Delta appointment on Tuesday.")]);
        Assert.False(f.Extractor.Input!.AllowCompanionMemory);
        Assert.DoesNotContain(f.Extractor.Input.Memories, m => m.Scope == MemoryScopes.Companion);
        Assert.Equal(3, await f.Db.ManagedMemories.CountAsync(m => m.Scope == MemoryScopes.Conversation && m.ScopeId == chat.Id));
        var profile = await f.Db.ManagedMemories.Where(m => m.Scope == MemoryScopes.Companion).ToListAsync();
        Assert.Contains(profile, m => m.Text == "User's preferred name is Robin.");
        Assert.Contains(profile, m => m.Text == "User prefers Hinglish.");
        Assert.All(profile, m => Assert.Equal(1, m.Version));
    }
    [Fact]
    public async Task CompanionDelete_TombstonesBothScopesAndKeepsCleanupJobs_WithoutAffectingAnotherCompanion()
    {
        await using var f = await Fixture.Create();
        var source = await f.Message("I prefer Hinglish. Acme interview is Monday.");
        await f.Extract(source, [f.Op(source, "language", "User prefers Hinglish.", profile: true),
            f.Op(source, "acme", "Acme interview is Monday.")]);
        var other = new Companion { UserId = f.User.Id, Name = "Other" };
        f.Db.Companions.Add(other);
        f.Db.ManagedMemories.Add(new ManagedMemory { UserId = f.User.Id, CompanionId = other.Id,
            Scope = "companion", ScopeId = other.Id, Category = "language", Key = "language", Text = "User prefers English.", Version = 1 });
        await f.Db.SaveChangesAsync();
        await new CompanionService(f.Db, f.Config).DeleteAsync(f.Companion.Id, f.User.Id);
        f.Db.ChangeTracker.Clear();
        Assert.False(await f.Db.Companions.AnyAsync(c => c.Id == f.Companion.Id));
        Assert.Empty(await f.Db.Conversations.Where(c => c.CompanionId == f.Companion.Id).ToListAsync());
        Assert.All(await f.Db.ManagedMemories.Where(m => m.CompanionId == f.Companion.Id).ToListAsync(), m =>
        { Assert.True(m.IsDeleted); Assert.Empty(m.Text); });
        Assert.Equal("User prefers English.", (await f.Db.ManagedMemories.SingleAsync(m => m.CompanionId == other.Id)).Text);
        var cleanup = await f.Db.ManagedMemoryJobs.AsNoTracking().Where(j => j.CompanionId == f.Companion.Id && j.TargetVersion == 2).ToListAsync();
        Assert.Equal(2, cleanup.Count);
        Assert.Empty(await f.Db.ManagedMemoryJobs.Where(j => j.Kind == "extract").ToListAsync());
        foreach (var job in cleanup) await f.Process(job);
        Assert.All(f.Vectors.Written, m => Assert.True(m.IsDeleted));
    }

    [Fact]
    public async Task LaterOptIn_CannotPromoteEvidenceFromAnEarlierOptedOutTurn()
    {
        await using var f = await Fixture.Create();
        var old = await f.Message("I prefer Hinglish.", consent: false);
        var current = await f.Message("That is my preferred language.");
        var op = f.Op(current, "language", "User prefers Hinglish.", profile: true) with
        { Evidence = [new(current.Id, current.Content), new(old.Id, old.Content)] };
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Extract(current, [op]));
        Assert.Empty(await f.Db.ManagedMemories.ToListAsync());
    }
    [Fact, Trait("Category", "SqlServer")]
    public async Task ExtractionContext_TiedTimestamps_UsesSqlServerGuidOrder()
    {
        await using var f = await Fixture.Create(sql: true);
        var a = await f.Message("m06"); var b = await f.Message("m07");
        f.Db.ConversationMessages.RemoveRange(a, b); await f.Db.SaveChangesAsync();
        var stamp = DateTime.UtcNow.AddMinutes(-1);
        a.Id = Guid.Parse("00000001-0000-0000-0000-000000000000");
        b.Id = Guid.Parse("00000000-0000-0000-0000-000000000001");
        a.CreatedAt = b.CreatedAt = stamp;
        f.Db.ConversationMessages.AddRange(a, b); await f.Db.SaveChangesAsync();
        var trigger = await f.Message("m08"); trigger.CreatedAt = stamp.AddSeconds(1); await f.Db.SaveChangesAsync();
        await f.Extract(trigger, []);
        Assert.Equal(new[] { "m06", "m07", "m08" }, f.Extractor.Input!.Messages.Select(m => m.Content));
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task ConcurrentUserEdit_InvalidatesInFlightExtractionPlan()
    {
        await using var f = await Fixture.Create(sql: true);
        var a = await f.Message("I prefer Hinglish.");
        await f.Extract(a, [f.Op(a, "language", "User prefers Hinglish.", profile: true)]);
        var profile = await f.Db.ManagedMemories.AsNoTracking().SingleAsync();
        f.Extractor.BeforeReturn = async () =>
        {
            await using var other = new CompanionDbContext(f.Options);
            await new MemoryManagementService(other).EditAsync(f.User.Id, f.Companion.Id, profile.Id,
                "User prefers English.", 1, default);
        };
        var b = await f.Message("I prefer French now.");
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => f.Extract(b,
            [f.Op(b, "language", "User prefers French.", id: profile.Id, profile: true)]));
        f.Db.ChangeTracker.Clear();
        Assert.Equal("User prefers English.", (await f.Db.ManagedMemories.SingleAsync()).Text);
        Assert.Null((await f.Db.ManagedMemoryJobs.SingleAsync(j => j.SourceMessageId == b.Id)).CompletedAt);
    }

    [Fact, Trait("Category", "SqlServer")]
    public async Task ProjectionAndDeletion_AreSerialized_ThenTombstoneRemovesVector()
    {
        await using var f = await Fixture.Create(sql: true);
        var source = await f.Message("Acme interview is Monday.");
        await f.Extract(source, [f.Op(source, "acme", "Acme interview is Monday.")]);
        var job = await f.Db.ManagedMemoryJobs.AsNoTracking().SingleAsync(j => j.Kind == "index");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Vectors.BeforeWrite = async () => { started.TrySetResult(); await release.Task.WaitAsync(TimeSpan.FromSeconds(10)); };
        var writing = f.Process(job);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var deleting = Task.Run(async () =>
        {
            await using var other = new CompanionDbContext(f.Options);
            var companion = await other.Companions.SingleAsync();
            await ManagedMemoryLifecycle.InvalidateAsync(other, companion, [f.Conversation.Id]);
            other.Conversations.Remove(await other.Conversations.SingleAsync());
            await other.SaveChangesAsync();
        });
        try
        {
            await Task.Delay(200); Assert.False(deleting.IsCompleted);
            release.TrySetResult(); await writing; await deleting.WaitAsync(TimeSpan.FromSeconds(10));
            f.Vectors.BeforeWrite = null;
            var cleanup = await f.Db.ManagedMemoryJobs.AsNoTracking().SingleAsync(j => j.Kind == "index" && j.TargetVersion == 2);
            await f.Process(cleanup);
            Assert.True(f.Vectors.Written.Last().IsDeleted); Assert.Empty(f.Vectors.Written.Last().Text);
        }
        finally { release.TrySetResult(); await writing; await deleting; }
    }

    [Theory, Trait("Category", "SqlServer")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkerFailure_CapsExtractionButKeepsProjectionRetryable(bool projection)
    {
        await using var f = await Fixture.Create(sql: true);
        var source = await f.Message("Acme interview is Monday.");
        ManagedMemoryJob job;
        if (projection)
        {
            await f.Extract(source, [f.Op(source, "acme", "Acme interview is Monday.")]);
            job = await f.Db.ManagedMemoryJobs.SingleAsync(j => j.Kind == "index");
            job.Attempts = 5; f.Vectors.FailWrite = true;
        }
        else
        {
            job = new ManagedMemoryJob { CompanionId = f.Companion.Id, SourceMessageId = source.Id, Attempts = 1 };
            f.Db.ManagedMemoryJobs.Add(job); f.Extractor.Fail = true;
        }
        await f.Db.SaveChangesAsync();
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Memory:Managed:MaxAttempts"] = "2", ["Memory:Managed:PollIntervalSeconds"] = "1" }).Build();
        var services = new ServiceCollection(); services.AddLogging(); services.AddSingleton<IConfiguration>(cfg);
        services.AddScoped(_ => new CompanionDbContext(f.Options));
        services.AddSingleton<IMemoryExtractor>(f.Extractor); services.AddSingleton<IManagedMemoryVectors>(f.Vectors);
        services.AddScoped<ManagedMemoryProcessor>(); services.AddSingleton<ManagedMemoryWorker>();
        await using var provider = services.BuildServiceProvider();
        var worker = provider.GetRequiredService<ManagedMemoryWorker>(); await worker.StartAsync(default);
        ManagedMemoryJob? result = null;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                await using var check = new CompanionDbContext(f.Options);
                result = await check.ManagedMemoryJobs.AsNoTracking().SingleAsync(j => j.Id == job.Id, limit.Token);
                if (result.LastError is not null) break;
                await Task.Delay(25, limit.Token);
            }
        }
        finally { await worker.StopAsync(default); }
        Assert.Equal(projection ? 6 : 2, result.Attempts);
        Assert.Equal(!projection, result.FailedAt.HasValue); Assert.Null(result.CompletedAt); Assert.Null(result.LockedBy);
        if (projection) Assert.True(result.NextAttemptAt > DateTime.UtcNow);
    }
    [Fact]
    public async Task IndependentTopics_UpdateOneTopic_KeepEvidenceAndDoNotDuplicate()
    {
        await using var f = await Fixture.Create();
        var a = await f.Message("My Acme interview is Monday. I prefer Hinglish.");
        await f.Extract(a, [f.Op(a, "acme_interview", "Acme interview is Monday."),
            f.Op(a, "language", "User prefers Hinglish.", profile: true)]);
        var b = await f.Message("My Beta interview is Thursday.");
        await f.Extract(b, [f.Op(b, "beta_interview", "Beta interview is Thursday.")]);
        var first = await f.Db.ManagedMemories.SingleAsync(m => m.Key == "acme_interview");
        var c = await f.Message("The Acme interview moved to Friday.");
        await f.Extract(c, [f.Op(c, first.Key, "Acme interview is Friday.", id: first.Id)]);
        Assert.Equal(3, await f.Db.ManagedMemories.CountAsync());
        f.Db.ChangeTracker.Clear();
        first = await f.Db.ManagedMemories.Include(m => m.Revisions).ThenInclude(r => r.Sources).SingleAsync(m => m.Id == first.Id);
        Assert.Equal(2, first.Version);
        Assert.Equal("Acme interview is Friday.", first.Text);
        Assert.Equal(2, first.Revisions.Count);
        Assert.Equal(new[] { a.Id, c.Id }.Order(), first.Revisions.Single(r => r.Version == 2).Sources.Select(s => s.MessageId).Order());
        var d = await f.Message("The Acme interview is Friday.");
        await f.Extract(d, [f.Op(d, first.Key, first.Text, id: first.Id)]);
        Assert.Equal(2, (await f.Db.ManagedMemories.AsNoTracking().SingleAsync(m => m.Id == first.Id)).Version);
        Assert.Equal("Beta interview is Thursday.", (await f.Db.ManagedMemories.SingleAsync(m => m.Key == "beta_interview")).Text);
    }

    [Fact]
    public async Task RepeatedFact_AdvancesSourceStampBeforeAnOlderConflictingJob()
    {
        await using var f = await Fixture.Create();
        var day1 = await f.Message("I live in Kolkata.");
        var day2 = await f.Message("I live in Pune.");
        var day3 = await f.Message("I live in Kolkata.");
        var start = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        day1.CreatedAt = start;
        day2.CreatedAt = start.AddDays(1);
        day3.CreatedAt = start.AddDays(2);
        await f.Db.SaveChangesAsync();

        await f.Extract(day1, [f.Op(day1, "home_city", "User lives in Kolkata.")]);
        var memory = await f.Db.ManagedMemories.AsNoTracking().SingleAsync();
        // The latest reaffirmation arrives before the intermediate correction.
        await f.Extract(day3, [f.Op(day3, "home_city", "User lives in Kolkata.", id: memory.Id)]);
        var reaffirmed = await f.Db.ManagedMemories.AsNoTracking().SingleAsync();
        Assert.Equal(day3.CreatedAt, reaffirmed.LastSourceAt);
        Assert.Equal(day3.Id, reaffirmed.LastSourceId);
        Assert.Equal(memory.Version, reaffirmed.Version);
        Assert.Single(await f.Db.ManagedMemoryJobs.Where(j => j.Kind == "index").ToListAsync());

        await f.Extract(day2, [f.Op(day2, "home_city", "User lives in Pune.", id: memory.Id)]);
        var final = await f.Db.ManagedMemories.AsNoTracking().SingleAsync();
        Assert.Equal("User lives in Kolkata.", final.Text);
        Assert.Equal(day3.CreatedAt, final.LastSourceAt);
        Assert.Equal(day3.Id, final.LastSourceId);
        Assert.All(await f.Db.ManagedMemoryJobs.Where(j => j.Kind == "extract").ToListAsync(),
            j => Assert.NotNull(j.CompletedAt));
    }

    [Fact]
    public async Task OlderJobCompletingLater_CannotOverwriteNewerFact()
    {
        await using var f = await Fixture.Create();
        var old = await f.Message("Acme interview is Monday.");
        var latest = await f.Message("Acme interview is Friday.");
        await f.Extract(latest, [f.Op(latest, "acme_interview", "Acme interview is Friday.")]);
        await f.Extract(old, [f.Op(old, "acme_interview", "Acme interview is Monday.")]);
        Assert.Equal("Acme interview is Friday.", (await f.Db.ManagedMemories.SingleAsync()).Text);
        Assert.Equal(1, (await f.Db.ManagedMemories.SingleAsync()).Version);
    }

    [Theory]
    [InlineData("assistant")]
    [InlineData("quote")]
    [InlineData("foreign-update")]
    [InlineData("profile-event")]
    [InlineData("opt-out")]
    [InlineData("missing-trigger")]
    [InlineData("missing-information")]
    public async Task InvalidExtraction_IsRejectedWithoutPartialWrites(string scenario)
    {
        await using var f = await Fixture.Create();
        var source = await f.Message("I prefer Hinglish.", consent: scenario != "opt-out");
        var op = f.Op(source, "language", "User prefers Hinglish.", profile: true);
        if (scenario == "assistant") { source.Role = "assistant"; await f.Db.SaveChangesAsync(); }
        if (scenario == "quote") op = op with { Evidence = [new(source.Id, "Invented exact quote")] };
        if (scenario == "foreign-update") op = op with { Action = "update", MemoryId = Guid.NewGuid() };
        if (scenario == "profile-event") op = op with { Category = "interview", Key = "interview" };
        if (scenario == "missing-trigger") op = op with { Evidence = [new(Guid.NewGuid(), "Hinglish")] };
        if (scenario == "missing-information") op = op with { Category = "preferred_name", Key = "preferred_name", Text = "User's name is not specified." };
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => f.Extract(source, [op]));
        Assert.Empty(await f.Db.ManagedMemories.ToListAsync());
        Assert.Empty(await f.Db.ManagedMemoryJobs.Where(j => j.Kind == "index").ToListAsync());
        Assert.All(await f.Db.ManagedMemoryJobs.ToListAsync(), j => Assert.Null(j.CompletedAt));
    }

    [Fact]
    public async Task NoUsefulFacts_CompletesJobWithoutCreatingMemory()
    {
        await using var f = await Fixture.Create();
        var source = await f.Message("Thanks!");
        await f.Extract(source, []);
        Assert.Empty(await f.Db.ManagedMemories.ToListAsync());
        Assert.NotNull((await f.Db.ManagedMemoryJobs.SingleAsync()).CompletedAt);
    }

    [Fact]
    public async Task Retrieval_SharesOnlyProfile_RespectsOptOutOwnerScopeAndVectorVersion()
    {
        await using var f = await Fixture.Create();
        var source = await f.Message("I prefer Hinglish. Acme interview is Monday.");
        await f.Extract(source, [f.Op(source, "language", "User prefers Hinglish.", profile: true),
            f.Op(source, "acme", "Acme interview is Monday.")]);
        var note = await f.Db.ManagedMemories.SingleAsync(m => m.Scope == "conversation");
        f.Vectors.Results = [new(note.Id, note.Version, .9f)];
        var own = await f.Context(f.Conversation.Id);
        Assert.Contains("Hinglish", own); Assert.Contains("Acme interview", own);
        var second = await f.NewConversation();
        var next = await f.Context(second.Id);
        Assert.Contains("Hinglish", next); Assert.DoesNotContain("Acme interview", next);
        Assert.Null(await f.Context(second.Id, profile: false));
        Assert.Null(await f.Context(second.Id, user: "different-user"));
        var otherCompanion = new Companion { UserId = f.User.Id, Name = "Other" };
        f.Db.Companions.Add(otherCompanion);
        var third = new Conversation { UserId = f.User.Id, CompanionId = otherCompanion.Id };
        f.Db.Conversations.Add(third); await f.Db.SaveChangesAsync();
        Assert.Null(await f.Context(third.Id, companion: otherCompanion.Id));
        f.Vectors.Results = [new(note.Id, note.Version - 1, .9f)];
        Assert.DoesNotContain("Acme interview", await f.Context(f.Conversation.Id));
        f.Vectors.Throw = true;
        Assert.Contains("Hinglish", await f.Context(f.Conversation.Id));
    }

    [Fact]
    public async Task EditForget_RequireOwnerAndVersion_ScrubHistoryAndSuppressRecreation()
    {
        await using var f = await Fixture.Create();
        var source = await f.Message("I prefer Hinglish.");
        await f.Extract(source, [f.Op(source, "language", "User prefers Hinglish.", profile: true)]);
        var memory = await f.Db.ManagedMemories.AsNoTracking().SingleAsync();
        var service = new MemoryManagementService(f.Db);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.ListAsync("other", f.Companion.Id, null, default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.EditAsync(f.User.Id, f.Companion.Id, memory.Id, "English", 9, default));
        var edited = await service.EditAsync(f.User.Id, f.Companion.Id, memory.Id, "User prefers English.", 1, default);
        Assert.Equal(2, edited.Version); Assert.Empty(edited.Sources);
        await service.ForgetAsync(f.User.Id, f.Companion.Id, memory.Id, 2, default);
        Assert.Empty(await service.ListAsync(f.User.Id, f.Companion.Id, f.Conversation.Id, default));
        Assert.All(await f.Db.MemoryRevisions.ToListAsync(), r => { Assert.False(r.IsValid); Assert.Empty(r.Text); });
        var next = await f.Message("I prefer Hinglish.");
        await f.Extract(next, [f.Op(next, "language", "User prefers Hinglish.", profile: true)]);
        Assert.True((await f.Db.ManagedMemories.SingleAsync()).IsSuppressed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteSourceChat_InvalidatesDerivedFacts_ButManualCorrectionCanRemain(bool manual)
    {
        await using var f = await Fixture.Create();
        var a = await f.Message("I prefer Hinglish. Acme interview is Monday.");
        await f.Extract(a, [f.Op(a, "language", "User prefers Hinglish.", profile: true), f.Op(a, "acme", "Acme interview is Monday.")]);
        var profile = await f.Db.ManagedMemories.AsNoTracking().SingleAsync(m => m.Scope == "companion");
        if (manual) await new MemoryManagementService(f.Db).EditAsync(f.User.Id, f.Companion.Id,
            profile.Id, "User prefers English.", profile.Version, default);
        await ManagedMemoryLifecycle.InvalidateAsync(f.Db, await f.Db.Companions.SingleAsync(), [f.Conversation.Id]);
        f.Db.Conversations.Remove(await f.Db.Conversations.SingleAsync());
        await f.Db.SaveChangesAsync(); f.Db.ChangeTracker.Clear();
        Assert.True((await f.Db.ManagedMemories.SingleAsync(m => m.Scope == "conversation")).IsDeleted);
        profile = await f.Db.ManagedMemories.SingleAsync(m => m.Scope == "companion");
        Assert.Equal(!manual, profile.IsDeleted);
        Assert.Equal(manual ? "User prefers English." : "", profile.Text);
        Assert.All(await f.Db.MemoryRevisions.Where(r => !r.IsManual).ToListAsync(), r => Assert.Empty(r.Text));
        Assert.NotEmpty(await f.Db.ManagedMemoryJobs.Where(j => j.Kind == "index").ToListAsync());
    }

    [Fact]
    public async Task DeleteLaterSource_RestoresEarlierValidProfileRevision()
    {
        await using var f = await Fixture.Create();
        var a = await f.Message("I prefer Hinglish.");
        await f.Extract(a, [f.Op(a, "language", "User prefers Hinglish.", profile: true)]);
        var profile = await f.Db.ManagedMemories.AsNoTracking().SingleAsync();
        var second = await f.NewConversation();
        var b = await f.Message("I prefer English now.", conversationId: second.Id);
        await f.Extract(b, [f.Op(b, "language", "User prefers English.", id: profile.Id, profile: true)]);
        await ManagedMemoryLifecycle.InvalidateAsync(f.Db, await f.Db.Companions.SingleAsync(), [second.Id]);
        f.Db.Conversations.Remove(await f.Db.Conversations.SingleAsync(c => c.Id == second.Id));
        await f.Db.SaveChangesAsync(); f.Db.ChangeTracker.Clear();
        profile = await f.Db.ManagedMemories.SingleAsync();
        Assert.Equal("User prefers Hinglish.", profile.Text); Assert.Equal(3, profile.Version);
    }

    [Fact]
    public async Task StaleProjectionJob_WritesLatestState_AndLostClaimCannotAcknowledge()
    {
        await using var f = await Fixture.Create();
        var source = await f.Message("I prefer Hinglish.");
        await f.Extract(source, [f.Op(source, "language", "User prefers Hinglish.", profile: true)]);
        var oldJob = await f.Db.ManagedMemoryJobs.AsNoTracking().SingleAsync(j => j.Kind == "index");
        var profile = await f.Db.ManagedMemories.AsNoTracking().SingleAsync();
        await new MemoryManagementService(f.Db).EditAsync(f.User.Id, f.Companion.Id, profile.Id, "User prefers English.", 1, default);
        await f.Process(oldJob);
        Assert.Equal("User prefers English.", f.Vectors.Written.Single().Text);
        Assert.Equal(2, f.Vectors.Written.Single().Version);
        var second = await f.Db.ManagedMemoryJobs.AsNoTracking().SingleAsync(j => j.Kind == "index" && j.TargetVersion == 2);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => f.Processor.ProcessAsync(second, Guid.NewGuid(), default));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task NormalAndStreaming_UseSameMemoryBlock_Recent20AndCurrentOnce(bool streaming, bool profileEnabled)
    {
        await using var f = await Fixture.Create();
        var seed = await f.Message("I prefer Hinglish.");
        await f.Extract(seed, [f.Op(seed, "language", "User prefers Hinglish.", profile: true)]);
        for (int i = 1; i <= 24; i++) await f.Message($"m{i:00}");
        using var client = new CaptureClient();
        var context = new ManagedMemoryContext(f.Db, f.Vectors, f.Config, NullLogger<ManagedMemoryContext>.Instance);
        var chat = new ChatServices(client, f.Db, new ChatOptions(), NullLogger<ChatServices>.Instance,
            new EmptySearch(), f.Config, context);
        var request = new ChatRequest { ConversationId = f.Conversation.Id, Message = "m25", UseCompanionMemory = profileEnabled };
        if (streaming) await foreach (var _ in chat.StreamResponseAsync(request, f.User.Id)) { }
        else await chat.GetResponseAsync(request, f.User.Id);
        Assert.Equal(ChatRole.System, client.Messages[0].Role);
        Assert.Single(client.Messages, m => m.Role == ChatRole.System);
        if (profileEnabled) { Assert.Contains("BACKGROUND MEMORY", client.Messages[1].Text); Assert.Contains("Hinglish", client.Messages[1].Text); }
        else Assert.DoesNotContain(client.Messages, m => m.Text.Contains("Hinglish"));
        Assert.Equal(Enumerable.Range(6, 20).Select(i => $"m{i:00}"), client.Messages.Skip(profileEnabled ? 2 : 1).Select(m => m.Text));
        Assert.Single(client.Messages, m => m.Text == "m25");
        var current = await f.Db.ConversationMessages.SingleAsync(m => m.Content == "m25");
        Assert.Equal(profileEnabled, current.AllowCompanionMemory);
        Assert.Equal(profileEnabled, (await f.Db.Conversations.SingleAsync()).UseCompanionMemory);
        Assert.Single(await f.Db.ManagedMemoryJobs.Where(j => j.SourceMessageId == current.Id).ToListAsync());
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection = new("Data Source=:memory:");
        public CompanionDbContext Db = null!;
        public DbContextOptions<CompanionDbContext> Options = null!;
        private bool sql;
        public ApplicationUser User = new() { Id = "memory-user", UserName = "memory-user" };
        public Companion Companion = null!;
        public Conversation Conversation = null!;
        public FakeExtractor Extractor = new();
        public FakeVectors Vectors = new();
        public IConfiguration Config = new ConfigurationBuilder().Build();
        private int clock;
        public ManagedMemoryProcessor Processor => new(Db, Extractor, Vectors, Config, NullLogger<ManagedMemoryProcessor>.Instance);
        public static async Task<Fixture> Create(bool sql = false)
        {
            var f = new Fixture { sql = sql };
            if (sql)
            {
                var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("COMPANION_TEST_SQLSERVER_CONNECTION_STRING")
                    ?? throw new InvalidOperationException("SQL Server test connection required."))
                    { InitialCatalog = $"CompanionManagedTests_{Guid.NewGuid():N}" };
                f.Options = new DbContextOptionsBuilder<CompanionDbContext>().UseSqlServer(connection.ConnectionString).Options;
            }
            else { await f.connection.OpenAsync(); f.Options = new DbContextOptionsBuilder<CompanionDbContext>().UseSqlite(f.connection).Options; }
            f.Db = new(f.Options);
            await f.Db.Database.EnsureCreatedAsync();
            f.Companion = new Companion { User = f.User, UserId = f.User.Id, Name = "Tutor" };
            f.Conversation = new Conversation { User = f.User, UserId = f.User.Id, Companion = f.Companion };
            f.Db.Conversations.Add(f.Conversation); await f.Db.SaveChangesAsync(); return f;
        }
        public async Task<Conversation> NewConversation()
        {
            var c = new Conversation { CompanionId = Companion.Id, UserId = User.Id };
            Db.Conversations.Add(c); await Db.SaveChangesAsync(); return c;
        }
        public async Task<ConversationMessage> Message(string text, bool consent = true, Guid? conversationId = null)
        {
            var message = new ConversationMessage { ConversationId = conversationId ?? Conversation.Id, Role = "user",
                Content = text, AllowCompanionMemory = consent, CreatedAt = DateTime.UtcNow.AddMinutes(-10).AddSeconds(++clock) };
            Db.ConversationMessages.Add(message); await Db.SaveChangesAsync(); return message;
        }
        public MemoryOperation Op(ConversationMessage source, string key, string text, Guid? id = null, bool profile = false)
            => new(id.HasValue ? "update" : "create", profile ? "companion" : "conversation", profile ? key : "event",
                key, text, id, [new(source.Id, source.Content)]);
        public async Task Extract(ConversationMessage message, List<MemoryOperation> operations)
        {
            Extractor.Plan = new(operations);
            var job = new ManagedMemoryJob { CompanionId = Companion.Id, SourceMessageId = message.Id };
            Db.ManagedMemoryJobs.Add(job); await Db.SaveChangesAsync(); await Process(job);
        }
        public async Task Process(ManagedMemoryJob job)
        {
            Db.ChangeTracker.Clear(); var token = Guid.NewGuid();
            await Db.ManagedMemoryJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s =>
                s.SetProperty(j => j.LockedBy, (Guid?)token).SetProperty(j => j.LockedUntil, (DateTime?)DateTime.UtcNow.AddMinutes(5)));
            await Processor.ProcessAsync(job, token, default); Db.ChangeTracker.Clear();
        }
        public Task<string?> Context(Guid conversationId, bool profile = true, string? user = null, Guid? companion = null)
            => new ManagedMemoryContext(Db, Vectors, Config, NullLogger<ManagedMemoryContext>.Instance)
                .GetContextAsync("interview?", user ?? User.Id, companion ?? Companion.Id, conversationId, profile, default);
        public async ValueTask DisposeAsync() { if (sql) await Db.Database.EnsureDeletedAsync(); await Db.DisposeAsync(); await connection.DisposeAsync(); }
    }
    private sealed class FakeExtractor : IMemoryExtractor
    {
        public ExtractionPlan Plan = new([]);
        public ExtractionInput? Input;
        public Func<Task>? BeforeReturn;
        public bool Fail;
        public async Task<ExtractionPlan> ExtractAsync(ExtractionInput input, CancellationToken ct)
        { Input = input; if (Fail) throw new InvalidOperationException("Synthetic extraction failure"); if (BeforeReturn is not null) await BeforeReturn(); return Plan; }
    }
    private sealed class FakeVectors : IManagedMemoryVectors
    {
        public IReadOnlyList<MemoryCandidate> Results = [];
        public List<ManagedMemory> Written = [];
        public bool Throw;
        public bool FailWrite;
        public Func<Task>? BeforeWrite;
        public async Task WriteAsync(ManagedMemory memory, CancellationToken ct)
        { if (FailWrite) throw new InvalidOperationException("Synthetic projection failure"); if (BeforeWrite is not null) await BeforeWrite(); Written.Add(memory); }
        public Task<IReadOnlyList<MemoryCandidate>> SearchAsync(string query, string userId, Guid companionId,
            Guid conversationId, int limit, CancellationToken ct)
            => Throw ? throw new InvalidOperationException("Synthetic outage") : Task.FromResult(Results);
    }
    private sealed class EmptySearch : IMessageMemorySearchService
    {
        public Task<IReadOnlyList<Guid>> SearchAsync(string query, string userId, Guid conversationId,
            IReadOnlyCollection<Guid> excludedMessageIds, int? limit = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Guid>>([]);
    }
    private sealed class CaptureClient : IChatClient
    {
        public ChatMessage[] Messages = [];
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        { Messages = messages.ToArray(); return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "reply"))); }
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        { Messages = messages.ToArray(); await Task.Yield(); yield return new(ChatRole.Assistant, "reply"); }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
