using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimonAguas.API.Migracoes
{
    /// <inheritdoc />
    public partial class AdicionarCustoUnitarioItemVenda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CustoUnitario",
                table: "ItensVenda",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustoUnitario",
                table: "ItensVenda");
        }
    }
}
