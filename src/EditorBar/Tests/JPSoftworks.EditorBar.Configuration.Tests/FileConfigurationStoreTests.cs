// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Text;
using JPSoftworks.EditorBar.Configuration.Persistence;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class FileConfigurationStoreTests : IDisposable
{
    private readonly string _testParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "EditorBar.Configuration.Tests"));
    private readonly string _id = Guid.NewGuid().ToString("N");
    private readonly string _directory;

    public FileConfigurationStoreTests()
    {
        this._directory = Path.Combine(this._testParent, this._id);
    }

    [Fact]
    public void WorktreeViewIsStoredPerSolutionOnlyWhenChanged()
    {
        var solution = Path.Combine(this._directory, "App.slnx");
        var view = SolutionWorktreeView.Load(solution)!;
        Assert.Equal(WorktreeViewSettings.Default, view.Settings);
        view.Save(view.Settings);
        Assert.False(Directory.Exists(this._directory));

        var settings = new WorktreeViewSettings(WorktreeViewSettings.SortField.LastActivity, WorktreeViewSettings.GroupField.Activity, true);
        view.Save(settings);
        var path = Path.Combine(this._directory, ".vs", "EditorBar", "App.slnx.worktrees.json");
        var document = StrictJson.Parse(File.ReadAllText(path));
        Assert.Equal(1, (int?)document["schemaVersion"]);
        Assert.Equal("LastActivity", (string?)document["view"]!["sort"]);
        Assert.Equal(settings, SolutionWorktreeView.Load(solution)!.Settings);
        Assert.Equal(WorktreeViewSettings.Default, SolutionWorktreeView.Load(Path.Combine(this._directory, "App.sln"))!.Settings);
        Assert.Equal(WorktreeViewSettings.Default, SolutionWorktreeView.Load(Path.Combine(this._directory, "App.slnf"))!.Settings);
        Assert.Null(SolutionWorktreeView.Load(null));
        Assert.Null(SolutionWorktreeView.Load("unsaved.sln"));
        Assert.Null(SolutionWorktreeView.Load(this._directory));

        SolutionWorktreeView.Load(solution)!.Save(WorktreeViewSettings.Default);
        Assert.Equal(WorktreeViewSettings.Default, SolutionWorktreeView.Load(solution)!.Settings);
    }

    [Fact]
    public void WorktreeGroupsRememberEachGroupingSeparately()
    {
        var solution = Path.Combine(this._directory, "App.slnx");
        var view = SolutionWorktreeView.Load(solution)!;
        Assert.Empty(view.Settings.CollapsedGroups);
        view.Save(view.Settings with { CollapsedGroups = ["Activity.Finished", "Agent.None"] });
        var restored = SolutionWorktreeView.Load(solution)!;
        Assert.Equal(new[] { "Activity.Finished", "Agent.None" }, restored.Settings.CollapsedGroups);
        Assert.Empty(SolutionWorktreeView.Load(Path.Combine(this._directory, "Other.slnx"))!.Settings.CollapsedGroups);
        restored.Save(view.Settings);
        Assert.Empty(SolutionWorktreeView.Load(solution)!.Settings.CollapsedGroups);
    }

    [Theory]
    [InlineData("""{"schemaVersion":1,"view":{"sort":"LastActivity","group":"Activity","descending":true}}""")]
    [InlineData("""{"schemaVersion":2,"view":{"sort":"LastActivity","group":"Activity","descending":true,"collapsedGroups":[]}}""")]
    public void WorktreeViewRejectsIncompleteOrFutureDocuments(string json)
    {
        var solution = Path.Combine(this._directory, "App.slnx");
        var path = Path.Combine(this._directory, ".vs", "EditorBar", "App.slnx.worktrees.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
        Assert.Throws<InvalidDataException>(() => SolutionWorktreeView.Load(solution));
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void WorktreeViewPreservesInvalidSettingsOnConcurrentChange()
    {
        var solution = Path.Combine(this._directory, "App.sln");
        var view = SolutionWorktreeView.Load(solution)!;
        var settings = new WorktreeViewSettings(WorktreeViewSettings.SortField.ChatTitle, WorktreeViewSettings.GroupField.Agent, false);
        view.Save(settings);
        var stale = SolutionWorktreeView.Load(solution)!;
        var path = Path.Combine(this._directory, ".vs", "EditorBar", "App.sln.worktrees.json");
        var invalid = File.ReadAllText(path).Replace("ChatTitle", "UnknownField");
        File.WriteAllText(path, invalid);
        Assert.Throws<IOException>(() => stale.Save(WorktreeViewSettings.Default));
        Assert.Throws<InvalidDataException>(() => SolutionWorktreeView.Load(solution));
        Assert.Equal(invalid, File.ReadAllText(path));
    }

    [Fact]
    public void BranchMarksAreLocalToTheSolutionRepositoryAndExactBranch()
    {
        var solution = Path.Combine(this._directory, "App.slnx");
        var repository = Path.Combine(this._directory, ".git");
        var other = Path.Combine(this._directory, "lib", ".git");
        var marks = SolutionBranchMarks.Load(solution, repository);
        Assert.False(Directory.Exists(this._directory));
        Assert.Equal(Path.Combine(this._directory, ".vs", "EditorBar", "App.slnx.branches.json"), marks.FilePath);
        var branch = new LabelStyleRule("feature/Case", System.Drawing.Color.Orange, "\U0001F680");
        marks.Save(new ContextLabelSettings([branch]));
        var saved = StrictJson.Parse(File.ReadAllText(marks.FilePath));
        Assert.Equal(1, (int?)saved["schemaVersion"]);
        var rule = saved["marks"]![0]!;
        Assert.Equal(branch.Icon, (string?)rule["icon"]);
        Assert.Null(rule["emoji"]);

        var restored = SolutionBranchMarks.Load(solution, repository.ToUpperInvariant());
        Assert.Equal(branch, restored.Find("feature/Case"));
        Assert.Null(restored.Find("feature/case"));
        Assert.Null(restored.Find("feature/Case/extra"));
        Assert.Null(restored.Find(null));
        Assert.Null(SolutionBranchMarks.Load(Path.Combine(this._directory, "App.sln"), repository).Find(branch.Pattern));
        var otherMarks = SolutionBranchMarks.Load(solution, other);
        Assert.Empty(otherMarks.Settings.Rules);
        var second = branch with { Icon = "\U0001F512" };
        otherMarks.Save(new ContextLabelSettings([second]));
        var firstMarks = SolutionBranchMarks.Load(solution, repository);
        Assert.Equal(branch, firstMarks.Find(branch.Pattern));
        firstMarks.Save(new ContextLabelSettings([]));
        Assert.Null(SolutionBranchMarks.Load(solution, repository).Find(branch.Pattern));
        Assert.Equal(second, SolutionBranchMarks.Load(solution, other).Find(branch.Pattern));
        Assert.Single(Directory.GetFiles(this._directory, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void OnlyGlobalBranchRulesRoamAcrossSolutionsUsingTheSameRepository()
    {
        const string branch = "feature/search";
        var blue = LabelStyleRule.Default with { Pattern = "feature/*", Accent = System.Drawing.Color.Blue, Icon = "\u2605" };
        var portable = ConfigurationDefaults.CreatePortable() with { GitBranch = new ContextLabelSettings([blue]) };
        var green = LabelStyleRule.Default with { Pattern = blue.Pattern, Accent = System.Drawing.Color.Green };
        var first = Path.Combine(this._directory, "App.slnx");
        var second = Path.Combine(this._directory, "Tools.slnx");
        SolutionBranchMarks.Load(first, "repo").Save(new ContextLabelSettings([green]));

        var payload = new RoamingDocument(portable).Write(null);
        var shared = RoamingDocument.Read(payload).Settings.GitBranch;
        var app = SolutionBranchMarks.Load(first, "repo");
        var tools = SolutionBranchMarks.Load(second, "repo");
        Assert.Equal(blue, Assert.Single(shared.Rules));
        Assert.Equal(green, Assert.Single(app.Settings.Rules));
        Assert.Equal(green with { Icon = blue.Icon }, shared.MatchBranch(branch, app.Find(branch)));
        Assert.Equal(blue, shared.MatchBranch(branch, tools.Find(branch)));
        Assert.False(File.Exists(tools.FilePath));
    }

    [Fact]
    public void BranchPatternsAreOrderedWithinTheRepositoryAndExactNamesTakePriority()
    {
        var solution = Path.Combine(this._directory, "App.slnx");
        var specific = LabelStyleRule.Default with { Pattern = "feature/*-cmdpal-*", Icon = "\U0001F6A9" };
        var general = LabelStyleRule.Default with { Pattern = "feature/*", Icon = "\U0001F512" };
        var exact = LabelStyleRule.Default with { Pattern = "feature/12-cmdpal-fix", Icon = "\U0001F41B" };
        var nested = LabelStyleRule.Default with { Pattern = "dev/jpolasek/b/*" };
        var release = LabelStyleRule.Default with { Pattern = "regex:^release/(v[0-9]+|stable)$" };
        SolutionBranchMarks.Load(solution, "repo").Save(new ContextLabelSettings([specific, general, exact, nested, release]));

        var restored = SolutionBranchMarks.Load(solution, "repo");
        Assert.Equal(exact, restored.Find(exact.Pattern));
        Assert.Equal(specific, restored.Find("feature/13-cmdpal-ui"));
        Assert.Equal(general, restored.Find("feature/dev/subtopic"));
        Assert.Equal(nested, restored.Find("dev/jpolasek/b/new-command"));
        Assert.Equal(release, restored.Find("release/v12"));
        Assert.Null(restored.Find("release/v12/test"));
        Assert.Null(restored.Find("Feature/13-cmdpal-ui"));
        Assert.Null(restored.Find("other/feature/subtopic"));
        Assert.Null(SolutionBranchMarks.Load(solution, "other").Find("feature/13-cmdpal-ui"));

        restored.Save(new ContextLabelSettings([general, specific, exact, LabelStyleRule.Default]));
        var reordered = SolutionBranchMarks.Load(solution, "repo");
        Assert.Equal(general, reordered.Find("feature/13-cmdpal-ui"));
        Assert.Equal(exact, reordered.Find(exact.Pattern));
        Assert.Equal(LabelStyleRule.Default, reordered.Find("main"));
        Assert.Null(reordered.Find(null));
        Assert.Null(reordered.Find(string.Empty));
    }

    [Fact]
    public void BranchMarksResolveOneSymbolAndAnIndependentColorWithoutCopyingFallbackValues()
    {
        var solution = Path.Combine(this._directory, "App.slnx");
        var color = LabelStyleRule.Default with { Pattern = "feature/*", Accent = System.Drawing.Color.Green };
        var icon = LabelStyleRule.Default with { Pattern = "regex:-cmdpal-", Icon = "\U0001F6A9" };
        var exact = LabelStyleRule.Default with { Pattern = "feature/12-cmdpal-fix", Icon = "\U0001F680" };
        var fallback = new LabelStyleRule("*", System.Drawing.Color.Red, "!");
        SolutionBranchMarks.Load(solution, "repo").Save(new ContextLabelSettings([color, icon, exact, fallback]));

        var restored = SolutionBranchMarks.Load(solution, "repo");
        Assert.Equal(exact with { Accent = color.Accent }, restored.Find(exact.Pattern));
        Assert.Equal(icon.Icon, restored.Find("feature/99-cmdpal-fix")!.Icon);
        Assert.Equal(color with { Icon = fallback.Icon }, restored.Find("feature/search"));
        Assert.Equal(exact, restored.Settings.Rules[2]);

        var changed = color with { Accent = System.Drawing.Color.Blue };
        var hidden = exact with { Pattern = "feature/13-cmdpal-fix", Icon = string.Empty };
        restored.Save(new ContextLabelSettings([changed, icon, exact, hidden]));
        var updated = SolutionBranchMarks.Load(solution, "repo");
        Assert.Equal(exact with { Accent = changed.Accent }, updated.Find(exact.Pattern));
        Assert.Equal(hidden with { Accent = changed.Accent }, updated.Find(hidden.Pattern));
    }

    [Fact]
    public async Task CombinedBranchEditsCheckBothScopesBeforeWritingMarks()
    {
        var solution = Path.Combine(this._directory, "App.slnx");
        var marks = SolutionBranchMarks.Load(solution, "repo");
        var updated = new ContextLabelSettings([LabelStyleRule.Default with { Pattern = "main", Icon = "\U0001F512" }]);
        var globalWrites = 0;
        Task SaveGlobalAsync()
        {
            globalWrites++;
            return Task.CompletedTask;
        }

        await marks.SaveWithGlobalAsync(marks.Settings, SaveGlobalAsync);
        Assert.Equal(1, globalWrites);
        Assert.False(Directory.Exists(this._directory));

        await Assert.ThrowsAsync<ConfigurationConflictException>(() => marks.SaveWithGlobalAsync(
            updated, () => throw new ConfigurationConflictException(ConfigurationScope.Portable)));
        Assert.False(File.Exists(marks.FilePath));
        await marks.SaveWithGlobalAsync(updated, SaveGlobalAsync);
        Assert.Equal(2, globalWrites);

        var stale = new ContextLabelSettings([LabelStyleRule.Default with { Pattern = "other" }]);
        await Assert.ThrowsAsync<IOException>(() => marks.SaveWithGlobalAsync(stale, SaveGlobalAsync));
        Assert.Equal(2, globalWrites);
        Assert.Equal(updated.Rules[0], SolutionBranchMarks.Load(solution, "repo").Find("main"));
    }

    [Fact]
    public void BranchPreviewInheritsGlobalRulesWithoutAddingSolutionRules()
    {
        const string branch = "feature/231-prepare-release";
        var style = new LabelStyleRule("Feature/*", System.Drawing.Color.Blue, "!");
        var globalRules = new ContextLabelSettings([style]);
        var marks = SolutionBranchMarks.Load(Path.Combine(this._directory, "App.slnx"), "repo");

        Assert.Equal(style, SolutionBranchMarks.Resolve(marks.Settings, branch, globalRules).Style);
        Assert.Null(marks.Find(branch));
        Assert.Empty(marks.Settings.Rules);

        var pattern = LabelStyleRule.Default with { Pattern = "feature/*", Icon = "+" };
        var exact = LabelStyleRule.Default with { Pattern = branch, Icon = string.Empty };
        var draft = new ContextLabelSettings([pattern, exact]);
        var preview = SolutionBranchMarks.Resolve(draft, branch, globalRules);
        Assert.Equal(exact with { Accent = style.Accent }, preview.Style);
        Assert.Equal(globalRules.MatchBranch(branch, SolutionBranchMarks.Resolve(draft, branch).Style), preview.Style);
        Assert.Equal(new BranchStyleSource(style, true), preview.Accent);
        Assert.Equal(new BranchStyleSource(exact, false), preview.Icon);
        var inherited = SolutionBranchMarks.Resolve(new ContextLabelSettings([pattern]), branch, globalRules);
        Assert.Equal(new BranchStyleSource(pattern, false), inherited.Icon);
        Assert.Equal("+", inherited.Style!.Icon);
        Assert.Equal(exact, draft.Rules[1]);
    }

    [Fact]
    public void BranchPreviewIdentifiesTheWinningRuleEvenWhenPatternsAndValuesOverlap()
    {
        const string branch = "feature/231-prepare-release";
        var exact = LabelStyleRule.Default with { Pattern = branch, Icon = "\u2605" };
        var wildcard = exact with { Pattern = "feature/*" };
        var globalRule = wildcard with { Accent = System.Drawing.Color.Blue };
        var styles = new ContextLabelSettings([globalRule]);
        var preview = SolutionBranchMarks.Resolve(new ContextLabelSettings([wildcard, exact]), branch, styles);

        Assert.NotNull(preview.Style);
        Assert.Equal(exact with { Accent = globalRule.Accent }, preview.Style);
        Assert.Equal("\u2605", preview.Style.Icon);
        Assert.Equal(new BranchStyleSource(globalRule, true), preview.Accent);
        Assert.Equal(new BranchStyleSource(exact, false), preview.Icon);

        var local = globalRule with { Icon = null };
        var regex = local with { Pattern = "regex:^feature/" };
        var reordered = SolutionBranchMarks.Resolve(new ContextLabelSettings([regex, local]), branch, styles);
        Assert.Equal(new BranchStyleSource(regex, false), reordered.Accent);
        Assert.Equal(new BranchStyleSource(globalRule, true), reordered.Icon);
        Assert.Equal(new BranchStyleSource(local, false),
            SolutionBranchMarks.Resolve(new ContextLabelSettings([local, regex]), branch, styles).Accent);
    }

    [Theory]
    [InlineData("fix/?.c", "fix/a.c", true)]
    [InlineData("fix/?.c", "fix/ab.c", false)]
    [InlineData("fix/?.c", "fix/abc", false)]
    [InlineData("regex:-cmdpal-", "feature/42-cmdpal-tests", true)]
    [InlineData("regex:-cmdpal-", "feature/42-CmdPal-tests", false)]
    public void BranchPatternsDistinguishWildcardsFromRegularExpressions(string pattern, string branch, bool expected)
    {
        Assert.Equal(expected, SolutionBranchMarks.Matches(pattern, branch));
    }

    [Fact]
    public void BranchMarksRejectAmbiguousRulesAndPreserveUnrecognizedOrChangedFiles()
    {
        var solution = Path.Combine(this._directory, "App.sln");
        var marks = SolutionBranchMarks.Load(solution, "repo");
        var mark = LabelStyleRule.Default with { Pattern = "topic/one" };
        foreach (var invalid in new[] { "", "topic name", "regex:", "regex:(" })
        {
            Assert.Throws<InvalidDataException>(() => marks.Save(new ContextLabelSettings([mark with { Pattern = invalid }])));
        }

        foreach (var invalidIcon in new[] { " ", "a\nb", "\u2028" })
        {
            Assert.Throws<InvalidDataException>(() => marks.Save(new ContextLabelSettings([mark with { Icon = invalidIcon }])));
        }

        Assert.Throws<InvalidDataException>(() => marks.Save(new ContextLabelSettings([mark, mark])));
        Assert.False(Directory.Exists(this._directory));

        marks.Save(new ContextLabelSettings([mark]));
        var stale = SolutionBranchMarks.Load(solution, "repo");
        const string future = "{\"schemaVersion\":999,\"marks\":[]}";
        File.WriteAllText(marks.FilePath, future);
        Assert.Throws<IOException>(() => stale.Save(new ContextLabelSettings([])));
        Assert.Throws<InvalidDataException>(() => SolutionBranchMarks.Load(solution, "repo"));
        Assert.Equal(future, File.ReadAllText(marks.FilePath));
        Assert.Null(SolutionBranchMarks.GetFilePath(null));
        Assert.Null(SolutionBranchMarks.GetFilePath("untitled.sln"));
        Assert.Null(SolutionBranchMarks.GetFilePath(Path.Combine(this._directory, "folder")));
    }

    [Fact]
    public async Task RealFilesRoundTripAcrossStoreInstances()
    {
        var first = await new ConfigurationMigrationCoordinator(new FileConfigurationStore(this._directory))
            .MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        var second = await new ConfigurationMigrationCoordinator(new FileConfigurationStore(this._directory))
            .MigrateForTestAsync(() => throw new InvalidOperationException("Must not capture twice."));
        Assert.Equal(first.Commit.Generation, second.Commit.Generation);
        Assert.Equal(PersistenceTestData.PortableJson(first.Configuration), PersistenceTestData.PortableJson(second.Configuration));
        Assert.False(second.WasMigrated);
        Assert.Equal(6, Directory.GetFiles(this._directory, "*", SearchOption.AllDirectories).Length);
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
        var bytes = File.ReadAllBytes(Path.Combine(this._directory, "current.json"));
        Assert.Equal((byte)'{', bytes[0]);
    }

    [Fact]
    public void OnlyOneStoreCanHoldTheMigrationLeaseAndReleaseAllowsRetry()
    {
        var first = new FileConfigurationStore(this._directory);
        var second = new FileConfigurationStore(this._directory);
        using (first.AcquireWriteLock())
        {
            Assert.Throws<IOException>(() => second.AcquireWriteLock());
        }

        using (second.AcquireWriteLock())
        {
            Assert.Throws<IOException>(() => first.AcquireWriteLock());
        }

        using var lease = first.AcquireWriteLock();
        Assert.NotNull(lease);
    }

    [Fact]
    public async Task PendingBackupCanBeRefreshedButDocumentsAndCommittedBackupAreImmutable()
    {
        var store = new FileConfigurationStore(this._directory);
        var original = ConfigurationJsonSerializer.SerializeBackup(PersistenceTestData.Backup());
        var replacement = ConfigurationJsonSerializer.SerializeBackup(PersistenceTestData.CustomizedBackup());
        using (store.AcquireWriteLock())
        {
            store.WriteLegacyBackup(original);
            Assert.Throws<IOException>(() => store.WriteLegacyBackup(replacement));
            store.ReplaceLegacyBackup(original, replacement);
            Assert.Equal(replacement, store.ReadLegacyBackup());
            var generation = Guid.NewGuid().ToString("N");
            store.WriteDocument(generation, ConfigurationScope.Portable, "first document");
            Assert.Throws<IOException>(() => store.WriteDocument(generation, ConfigurationScope.Portable, "second document"));
            Assert.Equal("first document", store.ReadDocument(generation, ConfigurationScope.Portable));
        }

        await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        using (store.AcquireWriteLock())
        {
            Assert.Throws<InvalidOperationException>(() => store.WriteLegacyBackup(original));
            Assert.Throws<InvalidOperationException>(() => store.ReplaceLegacyBackup(replacement, original));
            Assert.Throws<IOException>(() => store.CreateCommit(store.ReadCommit()!));
        }

        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("..\\outside")]
    [InlineData("../outside")]
    [InlineData("/absolute")]
    [InlineData("C:\\absolute")]
    [InlineData("")]
    public void UntrustedGenerationCannotEscapeTheStoreDirectory(string generation)
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        Assert.Throws<InvalidDataException>(() => store.ReadDocument(generation, ConfigurationScope.Portable));
        Assert.Throws<InvalidDataException>(() => store.WriteDocument(generation, ConfigurationScope.Portable, "data"));
        Assert.Equal(new[] { "migration.lock" }, Directory.GetFiles(this._directory).Select(Path.GetFileName));
    }

    [Fact]
    public void OnlyTheThreeConfigurationScopesHaveDocumentPaths()
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        Assert.Throws<ArgumentOutOfRangeException>(() => store.WriteDocument(Guid.NewGuid().ToString("N"), ConfigurationScope.MigrationMetadata, "data"));
    }

    [Fact]
    public async Task AnOrphanGenerationAndPartialTemporaryFileAreNotACommit()
    {
        var store = new FileConfigurationStore(this._directory);
        var orphan = Guid.NewGuid().ToString("N");
        var temporary = Path.Combine(this._directory, "current.json.interrupted.tmp");
        using (store.AcquireWriteLock())
        {
            store.WriteDocument(orphan, ConfigurationScope.Portable, "incomplete generation");
            File.WriteAllText(temporary, "{unfinished", Encoding.UTF8);
        }

        var result = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        Assert.True(result.WasMigrated);
        Assert.NotEqual(orphan, result.Commit.Generation);
        Assert.False(Directory.Exists(Path.Combine(this._directory, "generations", orphan)));
        Assert.Equal("{unfinished", File.ReadAllText(temporary));
    }

    [Fact]
    public async Task MissingCommittedDocumentIsAnErrorNotAFreshInstallation()
    {
        var store = new FileConfigurationStore(this._directory);
        var result = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        var marker = File.ReadAllBytes(Path.Combine(this._directory, "current.json"));
        File.Delete(Path.Combine(this._directory, "generations", result.Commit.Generation, "machine.json"));
        await Assert.ThrowsAsync<FileNotFoundException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException()));
        Assert.Equal(marker, File.ReadAllBytes(Path.Combine(this._directory, "current.json")));
    }

    [Fact]
    public async Task AnUnreadableMarkerIsNotTreatedAsAbsent()
    {
        var store = new FileConfigurationStore(this._directory);
        using (store.AcquireWriteLock())
        {
            Directory.CreateDirectory(Path.Combine(this._directory, "current.json"));
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void MissingFilesAreTheOnlyNormalEmptyState()
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        Assert.Null(store.ReadCommit());
        Assert.Null(store.ReadLegacyBackup());
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    public void RootDirectoryMustBeExplicitAndAbsolute(string directory)
    {
        Assert.Throws<ArgumentException>(() => new FileConfigurationStore(directory));
    }

    [Fact]
    public async Task OrdinarySavesRetainOnlyTheCurrentAndPreviousHeadsAcrossInstances()
    {
        var store = new FileConfigurationStore(this._directory);
        var migrated = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        var backup = store.ReadLegacyBackup();
        string secondGeneration;
        string thirdGeneration;
        using (store.AcquireWriteLock())
        {
            var repository = new ConfigurationRepository(store);
            var first = repository.ReadCurrent();
            var second = repository.Save(first, first.Snapshot.Configuration with
            {
                State = first.Snapshot.Configuration.State with { RatingRequests = 88 },
            }, CancellationToken.None);
            var third = repository.Save(second, second.Snapshot.Configuration with
            {
                Machine = second.Snapshot.Configuration.Machine with { TerminalCommand = "changed" },
            }, CancellationToken.None);
            Assert.Equal(second.CommitJson, File.ReadAllText(Path.Combine(this._directory, "history", second.Commit.Generation + ".json")));
            Assert.Equal(third.CommitJson, store.ReadCommit());
            secondGeneration = second.Commit.Generation;
            thirdGeneration = third.Commit.Generation;
        }

        var reloaded = await new ConfigurationMigrationCoordinator(new FileConfigurationStore(this._directory))
            .MigrateForTestAsync(() => throw new InvalidOperationException("Must not remigrate."));
        Assert.Equal(88, reloaded.Configuration.State.RatingRequests);
        Assert.Equal("changed", reloaded.Configuration.Machine.TerminalCommand);
        Assert.Equal(backup, store.ReadLegacyBackup());
        Assert.Equal(new[] { secondGeneration + ".json" },
            Directory.GetFiles(Path.Combine(this._directory, "history")).Select(Path.GetFileName));
        Assert.Equal(new[] { secondGeneration, thirdGeneration }.OrderBy(value => value),
            Directory.GetDirectories(Path.Combine(this._directory, "generations")).Select(Path.GetFileName).OrderBy(value => value));
        Assert.False(Directory.Exists(Path.Combine(this._directory, "generations", migrated.Commit.Generation)));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task RetentionCleanupPreservesUnknownGenerationDirectories()
    {
        var store = new FileConfigurationStore(this._directory);
        await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        var unknown = Path.Combine(this._directory, "generations", "owned-by-a-future-version");
        Directory.CreateDirectory(unknown);
        File.WriteAllText(Path.Combine(unknown, "data"), "keep");
        using (store.AcquireWriteLock())
        {
            var repository = new ConfigurationRepository(store);
            var current = repository.ReadCurrent();
            repository.Save(current, current.Snapshot.Configuration with
            {
                State = current.Snapshot.Configuration.State with { RatingRequests = 42 },
            }, CancellationToken.None);
        }

        Assert.Equal("keep", File.ReadAllText(Path.Combine(unknown, "data")));
    }

    [Fact]
    public async Task ReplacingAStaleHeadDoesNotArchiveOrOverwriteAnything()
    {
        var store = new FileConfigurationStore(this._directory);
        var original = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        using var lease = store.AcquireWriteLock();
        var marker = store.ReadCommit();
        var stale = ConfigurationJsonSerializer.SerializeCommit(original.Commit with { Generation = Guid.NewGuid().ToString("N") });
        var next = ConfigurationJsonSerializer.SerializeCommit(original.Commit with { Generation = Guid.NewGuid().ToString("N") });
        Assert.Throws<InvalidDataException>(() => store.ReplaceCommit(stale, next));
        Assert.Equal(marker, store.ReadCommit());
        Assert.False(store.HasCommitHistory());
    }

    [Fact]
    public async Task AConflictingArchiveIsAnErrorNotPermissionToOverwriteRecoveryData()
    {
        var store = new FileConfigurationStore(this._directory);
        var original = await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        using var lease = store.AcquireWriteLock();
        var marker = store.ReadCommit()!;
        var path = Path.Combine(this._directory, "history", original.Commit.Generation + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "existing recovery data");
        var next = ConfigurationJsonSerializer.SerializeCommit(original.Commit with { Generation = Guid.NewGuid().ToString("N") });
        Assert.Throws<InvalidDataException>(() => store.ReplaceCommit(marker, next));
        Assert.Equal(marker, store.ReadCommit());
        Assert.Equal("existing recovery data", File.ReadAllText(path));
    }

    [Theory]
    [InlineData(unchecked((int)0x80070020))]
    [InlineData(unchecked((int)0x80070497))]
    public void TransientReplacementRevalidatesBeforeEachRetry(int error)
    {
        var attempts = 0;
        var checks = 0;
        FileConfigurationStore.ReplaceWithRetry(
            () =>
            {
                Assert.Equal(attempts, checks);
                if (++attempts < 3)
                {
                    throw new IOException("Busy", error);
                }
            },
            () => checks++);

        Assert.Equal(3, attempts);
        Assert.Equal(2, checks);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070020), 4)]
    [InlineData(unchecked((int)0x80070497), 4)]
    [InlineData(unchecked((int)0x80070498), 1)]
    [InlineData(unchecked((int)0x80070499), 1)]
    [InlineData(unchecked((int)0x80070005), 1)]
    [InlineData(unchecked((int)0x80070070), 1)]
    public void ReplacementBoundsTransientRetriesAndSurfacesOtherErrorsImmediately(int error, int expectedAttempts)
    {
        var failure = new IOException("Replace failed", error);
        var attempts = 0;
        var checks = 0;
        var actual = Assert.Throws<IOException>(() => FileConfigurationStore.ReplaceWithRetry(
            () =>
            {
                attempts++;
                throw failure;
            },
            () => checks++));

        Assert.Same(failure, actual);
        Assert.Equal(expectedAttempts, attempts);
        Assert.Equal(expectedAttempts - 1, checks);
    }

    [Theory]
    [InlineData("other")]
    [InlineData(null)]
    public void AChangedOrRemovedMarkerStopsTheRetry(string? interveningEdit)
    {
        var store = new FileConfigurationStore(this._directory);
        using var lease = store.AcquireWriteLock();
        var path = Path.Combine(this._directory, "current.json");
        File.WriteAllText(path, "first");
        var attempts = 0;
        Assert.Throws<InvalidDataException>(() => FileConfigurationStore.ReplaceWithRetry(
            () =>
            {
                attempts++;
                if (interveningEdit == null)
                {
                    File.Delete(path);
                }
                else
                {
                    File.WriteAllText(path, interveningEdit);
                }

                throw new IOException("Busy", unchecked((int)0x80070497));
            },
            () => ConfigurationStoreReader.RequireEqual(store.ReadCommit(), "first")));

        Assert.Equal(1, attempts);
        Assert.Equal(interveningEdit, store.ReadCommit());
    }

    [Fact]
    public void AnOpenSettingsReaderCanFinishReadingTheOldCopyAfterReplacement()
    {
        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "settings.json");
        FileConfigurationStore.WritePortableFile(path, "first");
        using var reader = new StreamReader(FileConfigurationStore.OpenRead(path));
        FileConfigurationStore.WritePortableFile(path, "second");

        Assert.Equal("first", reader.ReadToEnd());
        Assert.Equal("second", FileConfigurationStore.ReadOptional(path));
    }

    [Fact]
    public void ATemporaryGapDuringASolutionSaveIsNotAnEmptySettingsFile()
    {
        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "App.slnx.branches.json");
        Assert.Null(new SolutionSettingsFile(path).Original);
        using (File.Create(path + ".lock"))
        {
            Assert.Throws<FileNotFoundException>(() => new SolutionSettingsFile(path));
        }

        File.WriteAllText(path, "published");
        Assert.Equal("published", new SolutionSettingsFile(path).Original);
    }

    [Fact]
    public void WindowsWaitsForAPendingLockDeletionWithoutRemovingALiveLock()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "settings.json.lock");
        const FileShare sharing = FileShare.ReadWrite | FileShare.Delete;
        using var owner = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, sharing, 1, FileOptions.DeleteOnClose);
        using var reader = File.Open(path, FileMode.Open, FileAccess.Read, sharing);
        Assert.Throws<IOException>(() => SolutionSettingsFile.CreateLock(path, _ => Assert.Fail("The lock is still held.")));
        owner.Dispose();

        var waits = 0;
        using var acquired = SolutionSettingsFile.CreateLock(path, _ =>
        {
            waits++;
            reader.Dispose();
        });

        Assert.True(waits > 0);
        Assert.True(acquired.CanWrite);
    }

    [Fact]
    public void WindowsReplacementReusesTheFlushedFileAfterAReaderLetsGo()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "settings.json");
        File.WriteAllText(path, "first");
        using var blocker = File.OpenRead(path);
        var checks = 0;
        FileConfigurationStore.WriteFile(path, "second", () =>
        {
            blocker.Dispose();
            checks++;
            var staged = Assert.Single(Directory.GetFiles(this._directory, "*.tmp"));
            Assert.Equal("second", File.ReadAllText(staged));
            Assert.Equal("first", File.ReadAllText(path));
        });

        Assert.True(checks > 0);
        Assert.Equal("second", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp"));
    }

    [Fact]
    public async Task WindowsPersistentLockDoesNotReplayTheGlobalSaveOrLoseTheSolutionFile()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Path.Combine(this._directory, "App.slnx.branches.json");
        new SolutionSettingsFile(path).Save("first");
        var file = new SolutionSettingsFile(path);
        var globalWrites = 0;
        using (File.OpenRead(path))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => file.SaveAsync("second", () =>
            {
                globalWrites++;
                return Task.CompletedTask;
            }));
        }

        Assert.Equal(1, globalWrites);
        Assert.Equal("first", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(this._directory));
        file.Save("second");
        Assert.Equal("second", File.ReadAllText(path));
    }

    [Fact]
    public async Task WindowsSharingFailureRetainsTheHeadAndAnArchivedHeadIsReusableOnRetry()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new FileConfigurationStore(this._directory);
        await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        using var lease = store.AcquireWriteLock();
        var repository = new ConfigurationRepository(store);
        var original = repository.ReadCurrent();
        var proposal = original.Snapshot.Configuration with { State = original.Snapshot.Configuration.State with { RatingRequests = 99 } };
        using (var reader = new FileStream(Path.Combine(this._directory, "current.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => repository.Save(original, proposal, CancellationToken.None));
            Assert.Equal(original.CommitJson, store.ReadCommit());
            Assert.True(store.HasCommitHistory());
        }

        var saved = repository.Save(original, proposal, CancellationToken.None);
        Assert.Equal(99, saved.Snapshot.Configuration.State.RatingRequests);
        Assert.Equal(saved.CommitJson, store.ReadCommit());
        Assert.Single(Directory.GetFiles(Path.Combine(this._directory, "history")));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task APortableRecoveryCopySurvivesUnrelatedWritesAndRotatesOnTheNextLayoutChange()
    {
        var store = new FileConfigurationStore(this._directory);
        await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        using var lease = store.AcquireWriteLock();
        var repository = new ConfigurationRepository(store);
        var initial = repository.ReadCurrent();
        var original = initial.Snapshot.Configuration;
        var imported = repository.Save(initial, original with { Portable = ConfigurationDefaults.CreatePortable() }, CancellationToken.None);
        var latest = repository.Save(imported, imported.Snapshot.Configuration with
        {
            State = original.State with { RatingRequests = 99 },
        }, CancellationToken.None);
        latest = repository.Save(latest, latest.Snapshot.Configuration with
        {
            Machine = original.Machine with { TerminalCommand = "local" },
        }, CancellationToken.None);

        var history = Path.Combine(this._directory, "history");
        var backup = Assert.Single(Directory.GetFiles(history, "*.editorbar.json"));
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(original.Portable), File.ReadAllText(backup));
        Assert.False(Directory.Exists(Path.Combine(this._directory, "generations", initial.Commit.Generation)));

        var restored = ConfigurationJsonSerializer.DeserializePortable(File.ReadAllText(backup));
        repository.Save(latest, latest.Snapshot.Configuration with { Portable = restored }, CancellationToken.None);
        var rotated = Assert.Single(Directory.GetFiles(history, "*.editorbar.json"));
        Assert.Equal(ConfigurationJsonSerializer.SerializePortable(imported.Snapshot.Configuration.Portable), File.ReadAllText(rotated));
    }

    [Fact]
    public void WindowsExportAllowsAnOpenWriterThatSharesReplacement()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "settings.json");
        File.WriteAllBytes(path, [0xff, 0x80]);
        using var writer = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        FileConfigurationStore.WritePortableFile(path, "updated");
        Assert.Equal("updated", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp"));
    }

    [Fact]
    public void WindowsExportWaitsForABriefExclusiveLockBeforeHashing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "settings.json");
        File.WriteAllText(path, "original");
        using var blocker = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var ready = new ManualResetEventSlim();
        var release = new Thread(() =>
        {
            ready.Set();
            Thread.Sleep(20);
            blocker.Dispose();
        });
        release.Start();
        ready.Wait();
        try
        {
            FileConfigurationStore.WritePortableFile(path, "updated");
        }
        finally
        {
            release.Join();
        }

        Assert.Equal("updated", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp"));
    }

    [Fact]
    public void WindowsExportLeavesAnExclusivelyLockedDestinationIntact()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "settings.json");
        File.WriteAllText(path, "original");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var error = Assert.Throws<IOException>(() => FileConfigurationStore.WritePortableFile(path, "updated"));
            Assert.Equal(unchecked((int)0x80070020), error.HResult);
        }

        Assert.Equal("original", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp"));
    }

    [Fact]
    public void FailedExportPreservesTheExistingFileAndCleansUpTemporaryData()
    {
        Directory.CreateDirectory(this._directory);
        var path = Path.Combine(this._directory, "settings.editorbar.json");
        FileConfigurationStore.WritePortableFile(path, "original");
        Assert.Throws<EncoderFallbackException>(() => FileConfigurationStore.WritePortableFile(path, "\ud800"));
        Assert.Equal("original", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(this._directory, "*.tmp"));
        FileConfigurationStore.WritePortableFile(path, "replacement");
        Assert.Equal("replacement", File.ReadAllText(path));
    }

    [Fact]
    public async Task AnotherInstanceCanRefreshDuringPostCommitProjectionWithoutANewFileEvent()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var projection = new DelayedDisable();
        ConfigurationService CreateService() => new(
            new FileConfigurationStore(this._directory),
            _ => Task.FromResult(PersistenceTestData.Backup()),
            projection,
            _ => { },
            threadingContext: null);

        var writer = CreateService();
        var reader = CreateService();
        await writer.InitializeAsync();
        await reader.InitializeAsync();
        var save = writer.UpdatePortableAsync(current => current with { General = current.General with { Enabled = false } });
        Task<ConfigurationSnapshot> refresh;
        try
        {
            await projection.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            refresh = reader.RefreshAsync();
            await Task.Delay(350);
            Assert.False(refresh.IsCompleted);
        }
        finally
        {
            projection.Resume.TrySetResult(true);
        }

        var saved = await save;
        var observed = await refresh.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(saved.Revision, observed.Revision);
        Assert.False(reader.Current.Configuration.Portable.General.Enabled);
    }

    [Fact]
    public async Task AWaitingReaderRetriesSharingViolationsAndCanCancelTheWait()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new FileConfigurationStore(this._directory);
        var reader = new FileConfigurationStore(this._directory);
        Task<IDisposable> pending;
        using (store.AcquireWriteLock())
        {
            pending = reader.AcquireWriteLockAsync(CancellationToken.None);
            Assert.False(pending.IsCompleted);
            using var cancellation = new CancellationTokenSource();
            var cancelled = reader.AcquireWriteLockAsync(cancellation.Token);
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.WaitAsync(TimeSpan.FromSeconds(2)));
        }

        using var acquired = await pending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Throws<IOException>(() => store.AcquireWriteLock());
    }

    [Fact]
    public async Task MissingHeadWithHistoryRequiresRecoveryInsteadOfRemigration()
    {
        var store = new FileConfigurationStore(this._directory);
        await new ConfigurationMigrationCoordinator(store).MigrateForTestAsync(PersistenceTestData.CustomizedBackup);
        using (store.AcquireWriteLock())
        {
            var repository = new ConfigurationRepository(store);
            var original = repository.ReadCurrent();
            repository.Save(original, original.Snapshot.Configuration with
            {
                State = original.Snapshot.Configuration.State with { RatingRequests = 99 },
            }, CancellationToken.None);
            File.Delete(Path.Combine(this._directory, "current.json"));
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => new ConfigurationMigrationCoordinator(store)
            .MigrateForTestAsync(() => throw new InvalidOperationException("Must not read legacy data.")));
        Assert.Null(store.ReadCommit());
        Assert.Single(Directory.GetFiles(Path.Combine(this._directory, "history")));
    }

    public void Dispose()
    {
        var resolved = Path.GetFullPath(this._directory);
        if (Path.GetDirectoryName(resolved) != this._testParent || Path.GetFileName(resolved) != this._id)
        {
            throw new InvalidOperationException("Refusing to remove a path outside this test's temporary directory.");
        }

        if (Directory.Exists(resolved))
        {
            Directory.Delete(resolved, true);
        }
    }

    private sealed class DelayedDisable : IConfigurationBootstrap
    {
        internal TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource<bool> Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task EnsureEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            if (!enabled)
            {
                this.Started.TrySetResult(true);
                await this.Resume.Task.WaitAsync(cancellationToken);
            }
        }
    }
}
