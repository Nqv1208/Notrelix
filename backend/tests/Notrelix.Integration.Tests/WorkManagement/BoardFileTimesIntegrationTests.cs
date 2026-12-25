using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Common.Storage;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Ordering;
using Notrelix.Application.Features.WorkManagement.Transfer;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Fields;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data.Ops;
using Notrelix.Infrastructure.Data.WorkManagement;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.WorkManagement;

/// <summary>
/// UC-WM-B29 and UC-WM-B31 through the worker and its own login (row-level security applies): it reads the time zone of the Workspace
/// the job belongs to, creates an Item with the due the file means there, and writes that due back on the same clock. Needs Docker locally.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class BoardFileTimesIntegrationTests(PostgresTestContainer db)
{
    private readonly OrgTreeTestHost _host = new(db);
    private readonly InMemoryStorageService _storage = new();

    [Theory]
    [InlineData("America/New_York", "2026-06-10T21:00:00Z", "2026-06-10T17:00:00-04:00")]
    [InlineData("Pacific/Kiritimati", "2026-06-10T03:00:00Z", "2026-06-10T17:00:00+14:00")]
    [InlineData(null, "2026-06-10T10:00:00Z", "2026-06-10T17:00:00+07:00")]
    public async Task TheWorkerReadsAndWritesADue_OnTheClockOfTheJobsWorkspace(string? timeZone, string due, string shown)
    {
        var stack = await _host.SeedWorkspaceAsync();
        var boardId = await _host.SeedBoardAsync(stack, "Contracts");
        var dueField = Field("Due", "a0", isSystem: true);
        var signed = Field("Signed", "a1", isSystem: false);
        BoardField Field(string name, string position, bool isSystem) => BoardField.Create(
            stack.AccountId, stack.WorkspaceId, boardId, name, FieldType.Date, FieldSettings.Empty(), FractionalIndex.Create(position), stack.OwnerId, _host.Now, isSystem: isSystem);
        await _host.WithSystemContextAsync(async seed =>
        {
            if (timeZone is not null)
                (await seed.Workspaces.IgnoreQueryFilters().SingleAsync(w => w.Id == stack.WorkspaceId))
                    .UpdateSettings(WorkspaceSettings.Create(timeZone: timeZone), stack.OwnerId, _host.Now);
            seed.BoardGroups.Add(BoardGroup.Create(stack.AccountId, stack.WorkspaceId, boardId, "Todo", Color.Create("#0079BF"), FractionalIndex.Create("a0"), stack.OwnerId, _host.Now));
            seed.BoardFields.AddRange(dueField, signed);
        });

        await ImportAsync(stack, boardId, "Title,Due,Signed\nTimed,10/06/2026 17:00,10/06/2026\nDay,2026-06-10,2026-06-10\n",
            [new(0, ImportPlanner.Title), new(1, dueField.Id.ToString()), new(2, signed.Id.ToString())]);

        (await _host.ReadAsync(c => c.BoardItems.IgnoreQueryFilters().Where(i => i.BoardId == boardId).Select(i => i.DueAt).ToListAsync()))
            .Should().Equal(DateTimeOffset.Parse(due), DateTimeOffset.Parse(due));

        var lines = Encoding.UTF8.GetString(await ExportAsync(stack, boardId, TabularWriter.Csv)).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var headers = lines[0].Split(',').ToList();
        lines.Skip(1).Select(l => l.Split(',')).Select(cells => (cells[headers.IndexOf("Due date")], cells[headers.IndexOf("Signed")]))
            .Should().Equal((shown, "2026-06-10"), (shown, "2026-06-10"));

        var sheet = TabularReader.Read(await ExportAsync(stack, boardId, TabularWriter.Xlsx));
        var column = sheet.Headers.ToList().IndexOf($"Due date ({timeZone ?? WorkspaceProfile.DefaultTimeZone})");
        sheet.Rows.Select(r => r.Cells[column]).Should().Equal("2026-06-10T17:00:00", "2026-06-10T17:00:00");
    }

    private async Task ImportAsync(OrgStack stack, Guid boardId, string csv, ColumnMap[] mapping)
    {
        var jobId = Guid.NewGuid();
        var key = $"{stack.AccountId:N}/{stack.WorkspaceId:N}/transfers/{jobId:N}";
        await _storage.WriteAsync(key, new MemoryStream(Encoding.UTF8.GetBytes(csv)), "text/csv", CancellationToken.None);
        var job = await RunAsync(stack, boardId, TransferKind.Import, jobId, TabularWriter.Csv, TransferJson.Write(new ImportOptions(
            stack.AccountId, "Contracts.csv", TabularWriter.Csv, csv.Length, key, 2, ["Title", "Due", "Signed"], mapping)));
        job.Status.Should().Be(TransferStatus.Succeeded, job.DetailJson);
    }

    private async Task<byte[]> ExportAsync(OrgStack stack, Guid boardId, string format)
    {
        var job = await RunAsync(stack, boardId, TransferKind.Export, Guid.NewGuid(), format,
            TransferJson.Write(new ExportOptions(stack.AccountId, $"Contracts.{format}", BoardExportBuilder.ScopeAll, null, null, "en")));
        job.Status.Should().Be(TransferStatus.Ready, job.DetailJson);
        return _storage.Files[job.StorageKey!];
    }

    private async Task<TransferJob> RunAsync(OrgStack stack, Guid boardId, TransferKind kind, Guid jobId, string format, string options)
    {
        await _host.WithSystemContextAsync(seed =>
        {
            new BoardTransferJobs(seed).Add(new TransferJob
            {
                Kind = kind,
                Id = jobId,
                WorkspaceId = stack.WorkspaceId,
                BoardId = boardId,
                UserId = stack.OwnerId,
                Status = TransferStatus.Queued,
                Format = format,
                OptionsJson = options,
                CreatedAt = _host.Now,
            });
            return Task.CompletedTask;
        });
        using var worker = _host.CreateProvider(stack.AccountId, stack.OwnerId, services =>
        {
            services.AddSingleton<IStorageService>(_storage);
            services.AddScoped<IBoardTransferJobs, BoardTransferJobs>();
            services.AddSingleton<ITransferProgress, TransferProgress>();
            services.AddScoped<IBoardItemKeyAllocator, PostgresBoardItemKeyAllocator>();
            services.AddScoped<IWorkOrderingScopeLock, PostgresWorkOrderingScopeLock>();
            services.AddScoped<BoardExportBuilder>();
            services.AddScoped<ImportPeopleDirectory>();
            services.AddScoped<BoardTransferRunner>();
            services.AddScoped(sp => PostgresTestContainer.CreateContextFor(_host.Database.WorkerConnectionString, sp.GetRequiredService<ICurrentTenantContext>()));
        });
        // The database is shared, so another test's queued job may come first.
        for (var more = true; more;)
        {
            using var scope = worker.CreateScope();
            more = await scope.ServiceProvider.GetRequiredService<BoardTransferRunner>().RunNextAsync(CancellationToken.None);
        }

        return (await _host.ReadAsync(c => new BoardTransferJobs(c).FindAsync(kind, jobId, CancellationToken.None)))!;
    }
}
