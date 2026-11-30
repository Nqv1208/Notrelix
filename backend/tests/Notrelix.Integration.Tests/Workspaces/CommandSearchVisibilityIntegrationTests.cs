using Notrelix.Application.Features.Workspaces.Search.Queries.CommandSearch;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Documents.Blocks;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using AppNotFound = Notrelix.Application.Common.Exceptions.NotFoundException;

namespace Notrelix.Integration.Tests.Workspaces;

/// <summary>
/// The command palette's search on PostgreSQL through the real pipeline, the real Governance visibility and the real
/// search facts (ADR-010): a person finds only the Boards and Items they can read, a Private Board outside their reach
/// is neither listed nor counted, a Guest finds only what was shared with them, a Board shared afterwards appears at
/// once, a person who is not a member is told the workspace does not exist, and a short or empty query answers empty.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class CommandSearchVisibilityIntegrationTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private readonly OrgTreeTestHost _host;

    public CommandSearchVisibilityIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
        _host = new OrgTreeTestHost(db);
    }

    public async Task InitializeAsync() => await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Seeded(OrgStack Stack, Guid Open, Guid Secret, Guid Member, Guid Guest, Guid Outsider, Guid OpenItem = default, Guid SecretItem = default);

    private async Task<Seeded> SeedAsync()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var member = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Member");
        var guest = await _host.AddMemberAsync(stack, WorkspaceRole.Guest, "Guest");
        var outsider = await _host.AddOutsiderAsync(stack);
        var open = await _host.SeedBoardAsync(stack, "Zeta Roadmap");
        var secret = await _host.SeedBoardAsync(stack, "Zeta Secret", BoardVisibility.Private);
        var openItem = await _host.SeedAssignedItemAsync(stack, open, stack.OwnerId, "Zeta invoice open");
        var secretItem = await _host.SeedAssignedItemAsync(stack, secret, stack.OwnerId, "Zeta invoice secret");
        return new Seeded(stack, open, secret, member, guest, outsider, openItem, secretItem);
    }

    private async Task<CommandSearchDto> SearchAsync(OrgStack stack, Guid userId, string? text)
    {
        using var provider = _host.CreateProvider(stack.AccountId, userId);
        return await OrgTreeTestHost.QueryAsync(provider, new CommandSearchQuery(stack.WorkspaceId, text));
    }

    [Fact]
    public async Task APrivateBoardOutsideTheCallersReach_IsNeitherFoundNorCounted_ButTheOwnerFindsIt()
    {
        var s = await SeedAsync();

        var asMember = await SearchAsync(s.Stack, s.Member, "zeta");
        asMember.Boards.Select(b => b.Id).Should().Equal(s.Open);
        asMember.Boards.Single().MatchedItems.Should().Be(1, "the count never includes an Item of a Board the caller cannot read");
        asMember.Work.Select(w => w.BoardId).Should().OnlyContain(id => id == s.Open);
        asMember.Work.Select(w => w.Title).Should().Equal("Zeta invoice open");

        var asOwner = await SearchAsync(s.Stack, s.Stack.OwnerId, "zeta");
        asOwner.Boards.Select(b => b.Id).Should().BeEquivalentTo(new[] { s.Open, s.Secret });
        asOwner.Work.Select(w => w.Title).Should().BeEquivalentTo("Zeta invoice open", "Zeta invoice secret");
    }

    [Fact]
    public async Task AGuestFindsNothingUntilABoardIsSharedWithThem_ThenOnlyThatBoard()
    {
        var s = await SeedAsync();

        var before = await SearchAsync(s.Stack, s.Guest, "zeta");
        before.Boards.Should().BeEmpty("a Guest has no Board but those shared with them");
        before.Work.Should().BeEmpty();
        before.Docs.Should().BeEmpty();

        await _host.SeedBoardMemberAsync(s.Open, s.Guest, BoardRole.Guest);
        var after = await SearchAsync(s.Stack, s.Guest, "zeta");
        after.Boards.Select(b => b.Id).Should().Equal(s.Open);
        after.Work.Select(w => w.BoardId).Should().OnlyContain(id => id == s.Open);
    }

    [Fact]
    public async Task ABoardSharedWithAMemberAfterwards_AppearsOnTheNextSearch()
    {
        var s = await SeedAsync();
        (await SearchAsync(s.Stack, s.Member, "secret")).Boards.Should().BeEmpty();

        await _host.SeedBoardMemberAsync(s.Secret, s.Member, BoardRole.Member);

        (await SearchAsync(s.Stack, s.Member, "secret")).Boards.Select(b => b.Id).Should().Equal(s.Secret);
    }

    [Fact]
    public async Task ANonMember_IsToldTheWorkspaceDoesNotExist()
    {
        var s = await SeedAsync();
        using var provider = _host.CreateProvider(s.Stack.AccountId, s.Outsider);

        var search = () => OrgTreeTestHost.QueryAsync(provider, new CommandSearchQuery(s.Stack.WorkspaceId, "zeta"));

        await search.Should().ThrowAsync<AppNotFound>();
    }

    [Fact]
    public async Task APageWhoseTextMatches_IsFoundAfterTitleMatches_WithAnExcerpt_AndADeletedBlockIsNot_UCDCTG07()
    {
        var s = await SeedAsync();
        var titled = await _host.SeedPageAsync(s.Stack, "Payroll FAQ");
        var handbook = await _host.SeedPageAsync(s.Stack, "Sổ tay nhân sự");
        var stale = await _host.SeedPageAsync(s.Stack, "Old notes");
        Block Text(Guid page, string position, string text) => Block.CreateRoot(s.Stack.AccountId, s.Stack.WorkspaceId, page, BlockType.Text,
            BlockContent.Create(JsonValue.Create(System.Text.Json.JsonSerializer.Serialize(new { v = 1, runs = new[] { new { text, marks = Array.Empty<object>() } } }))),
            FractionalIndex.Create(position), s.Stack.OwnerId, DateTimeOffset.UtcNow);
        await _host.WithSystemContextAsync(seed =>
        {
            seed.Blocks.Add(Text(handbook, "a0", "Mục lục"));
            seed.Blocks.Add(Text(handbook, "a1", "Bảng lương (PAYROLL) chốt ngày 25 hằng tháng."));
            var gone = Text(stale, "a0", "payroll before the move");
            gone.Delete(s.Stack.OwnerId, DateTimeOffset.UtcNow);
            seed.Blocks.Add(gone);
            return Task.CompletedTask;
        });

        var result = await SearchAsync(s.Stack, s.Stack.OwnerId, "payroll");

        result.Docs.Select(d => d.Id).Should().Equal(titled, handbook);
        result.Docs[0].Match.Kind.Should().Be("title");
        result.Docs[1].Match.Should().Be(new CommandSearchMatchDto("content", "…PAYROLL) chốt ngày 25 hằng tháng."));

        // The migration filled the column and built the trigram index the match uses.
        await _host.WithSystemContextAsync(async db =>
        {
            var indexes = await db.Database.SqlQueryRaw<string>(
                "SELECT indexname AS \"Value\" FROM pg_indexes WHERE schemaname = 'docs' AND indexname = 'ix_blocks_search_text_trgm'").ToListAsync();
            indexes.Should().ContainSingle();
        });
    }

    [Fact]
    public async Task ACommentOnAHiddenBoardsItem_NeverAppears_WhileOneOnAReadableItemOrPageDoes_UCCOLG16()
    {
        var s = await SeedAsync();
        var page = await _host.SeedPageAsync(s.Stack, "Close process");
        Comment On(string kind, Guid id, string text, int minutes) => Comment.Create(s.Stack.AccountId, s.Stack.WorkspaceId,
            ResourceRef.Create(ResourceKind.Create(kind), id, s.Stack.WorkspaceId), text, s.Stack.OwnerId, DateTimeOffset.UtcNow.AddMinutes(minutes));
        await _host.WithSystemContextAsync(seed =>
        {
            seed.Comments.Add(On("work-management.board-item", s.OpenItem, "Đã **đối chiếu** xong 38/42 nhà cung cấp", -2));
            seed.Comments.Add(On("work-management.board-item", s.SecretItem, "doi chieu the secret ledger", -1));
            seed.Comments.Add(On("documents.page", page, "Mục 3 cần đối chiếu lại", -3));
            var gone = On("documents.page", page, "đối chiếu removed", 0);
            gone.Delete(s.Stack.OwnerId, DateTimeOffset.UtcNow);
            seed.Comments.Add(gone);
            return Task.CompletedTask;
        });

        var asMember = await SearchAsync(s.Stack, s.Member, "doi chieu");
        asMember.Comments.Select(c => c.TargetId).Should().Equal([s.OpenItem, page], "newest first, and the hidden board's comment is never returned");
        asMember.Comments[0].Should().Match<CommandSearchCommentDto>(c =>
            c.TargetKind == "item" && c.TargetTitle == "Zeta invoice open" && c.BoardId == s.Open && c.Snippet == "…đối chiếu xong 38/42 nhà cung cấp");
        asMember.Comments[1].TargetKind.Should().Be("page");

        var asOwner = await SearchAsync(s.Stack, s.Stack.OwnerId, "doi chieu");
        asOwner.Comments.Select(c => c.TargetId).Should().Equal([s.SecretItem, s.OpenItem, page]);

        var asGuest = await SearchAsync(s.Stack, s.Guest, "doi chieu");
        asGuest.Comments.Should().BeEmpty("nothing was shared with the guest");

        await _host.WithSystemContextAsync(async db =>
        {
            var index = await db.Database.SqlQueryRaw<string>(
                "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE schemaname = 'collab' AND indexname = 'ix_comments_content_trgm'").ToListAsync();
            index.Should().ContainSingle().Which.Should().Contain("gin_trgm_ops", "the migration built the expression trigram index the match uses");
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("z")]
    [InlineData("  z ")]
    public async Task AnEmptyOrShortQuery_AnswersEmptyForEveryone(string? text)
    {
        var s = await SeedAsync();

        var result = await SearchAsync(s.Stack, s.Stack.OwnerId, text);

        result.Work.Should().BeEmpty();
        result.Docs.Should().BeEmpty();
        result.Boards.Should().BeEmpty();
    }
}
