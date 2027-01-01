using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimonAguas.API.Migracoes
{
    /// <inheritdoc />
    public partial class AdicionarResponsaveisOperacoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RegistradoPor",
                table: "Vendas",
                type: "varchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResponsavelId",
                table: "Vendas",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistradoPor",
                table: "Pagamentos",
                type: "varchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResponsavelId",
                table: "Pagamentos",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistradoPor",
                table: "MovimentacoesEstoque",
                type: "varchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResponsavelId",
                table: "MovimentacoesEstoque",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistradoPor",
                table: "Despesas",
                type: "varchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResponsavelId",
                table: "Despesas",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RegistradoPor",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "ResponsavelId",
                table: "Vendas");

            migrationBuilder.DropColumn(
                name: "RegistradoPor",
                table: "Pagamentos");

            migrationBuilder.DropColumn(
                name: "ResponsavelId",
                table: "Pagamentos");

            migrationBuilder.DropColumn(
                name: "RegistradoPor",
                table: "MovimentacoesEstoque");

            migrationBuilder.DropColumn(
                name: "ResponsavelId",
                table: "MovimentacoesEstoque");

            migrationBuilder.DropColumn(
                name: "RegistradoPor",
                table: "Despesas");

            migrationBuilder.DropColumn(
                name: "ResponsavelId",
                table: "Despesas");
        }
    }
}
