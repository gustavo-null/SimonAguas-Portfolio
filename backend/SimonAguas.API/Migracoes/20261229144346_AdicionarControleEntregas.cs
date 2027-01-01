using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimonAguas.API.Migracoes
{
    /// <inheritdoc />
    public partial class AdicionarControleEntregas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DataEntrega",
                table: "Vendas",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "EntregaAcompanhada",
                table: "Vendas",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "EntreguePor",
                table: "Vendas",
                type: "varchar(256)",
                maxLength: 256,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DataEntrega",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "EntregaAcompanhada",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "EntreguePor",
                table: "Vendas");
        }
    }
}
