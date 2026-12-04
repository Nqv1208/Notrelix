using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notrelix.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Apple is no longer a sign-in provider. The provider column holds the enum name, so a leftover 'Apple' row could no
    /// longer be read; it is removed. The model is unchanged, which is why there is no model snapshot change.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261204030000_RemoveAppleSignIn")]
    public partial class RemoveAppleSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM identity.oauth_accounts WHERE provider = 'Apple';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
