using Notrelix.Application.Features.Accounts.Scim;

namespace Notrelix.Infrastructure.Data;

/// <summary>The directory's database functions (062_scim.sql), run in the request's transaction.</summary>
public sealed class ScimStore(ApplicationDbContext context) : IScimStore
{
    public async Task<ScimPrincipal?> EnterAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var rows = await context.Database.SqlQuery<ScimPrincipal>($"""
            SELECT directory_id, account_id, operating, default_workspace_ids, default_workspace_role
              FROM ops.enter_scim_scope({tokenHash})
            """).ToListAsync(cancellationToken);
        return rows.SingleOrDefault();
    }

    public async Task<ScimPerson> FindPersonAsync(string email, CancellationToken cancellationToken)
    {
        var rows = await context.Database.SqlQuery<ScimPerson>($"""
            SELECT domain_verified, user_id, user_active, taken_elsewhere
              FROM ops.scim_person({email})
            """).ToListAsync(cancellationToken);
        return rows.Single();
    }

    public Task CreatePersonAsync(Guid userId, string email, string name, string passwordHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT ops.scim_create_person({userId}, {email}, {name}, {passwordHash}, {now})", cancellationToken);

    public Task RenamePersonAsync(Guid userId, string name, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT ops.scim_rename_person({userId}, {name}, {now})", cancellationToken);

    public async Task<string> JoinMemberAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        (await context.Database.SqlQuery<string>($"SELECT ops.scim_join_member({userId}, {now}) AS \"Value\"")
            .ToListAsync(cancellationToken)).Single();

    public async Task<ScimEndResult> EndMemberAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        (await context.Database.SqlQuery<ScimEndResult>($"""
            SELECT outcome, workspace_ids FROM ops.scim_end_member({userId}, {now})
            """).ToListAsync(cancellationToken)).Single();

    public async Task<bool> JoinWorkspaceAsync(Guid workspaceId, Guid userId, string role, DateTimeOffset now, CancellationToken cancellationToken) =>
        (await context.Database.SqlQuery<bool>($"SELECT ops.scim_join_workspace({workspaceId}, {userId}, {role}, {now}) AS \"Value\"")
            .ToListAsync(cancellationToken)).Single();

    public Task RecordRunAsync(Guid directoryId, int created, int updated, int disabled, string? error, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT ops.scim_record_run({directoryId}, {created}, {updated}, {disabled}, {error}, {now})", cancellationToken);
}
