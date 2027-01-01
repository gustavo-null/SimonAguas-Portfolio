using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimonAguas.API.Migracoes
{
    /// <inheritdoc />
    public partial class AdicionarTransferenciaAgua : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AdicionalTransferencia",
                table: "Produtos",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "AdicionalUnitario",
                table: "ItensVenda",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "AvisoRegistrado",
                table: "ItensVenda",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RecusouCompra",
                table: "ItensVenda",
                type: "tinyint(1)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AdicionalTransferencia",
                table: "Produtos");

            migrationBuilder.DropColumn(
                name: "AdicionalUnitario",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "AvisoRegistrado",
                table: "ItensVenda");

            migrationBuilder.DropColumn(
                name: "RecusouCompra",
                table: "ItensVenda");
        }
    }
}
