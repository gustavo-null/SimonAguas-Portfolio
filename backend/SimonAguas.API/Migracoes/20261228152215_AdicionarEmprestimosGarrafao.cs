using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SimonAguas.API.Migracoes
{
    /// <inheritdoc />
    public partial class AdicionarEmprestimosGarrafao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmprestimosGarrafao",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    IdSincronizacao = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClienteId = table.Column<int>(type: "int", nullable: false),
                    ProdutoId = table.Column<int>(type: "int", nullable: false),
                    VendaId = table.Column<int>(type: "int", nullable: true),
                    DataEmprestimo = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Quantidade = table.Column<int>(type: "int", nullable: false),
                    Saldo = table.Column<int>(type: "int", nullable: false),
                    ResponsavelId = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true),
                    RegistradoPor = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmprestimosGarrafao", x => x.Id);
                    table.CheckConstraint("CK_Emprestimo_Saldo", "Quantidade > 0 AND Saldo >= 0 AND Saldo <= Quantidade");
                    table.ForeignKey(
                        name: "FK_EmprestimosGarrafao_Clientes_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Clientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmprestimosGarrafao_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmprestimosGarrafao_Vendas_VendaId",
                        column: x => x.VendaId,
                        principalTable: "Vendas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DevolucoesGarrafao",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    IdSincronizacao = table.Column<Guid>(type: "char(36)", nullable: false),
                    EmprestimoId = table.Column<int>(type: "int", nullable: false),
                    Quantidade = table.Column<int>(type: "int", nullable: false),
                    DataDevolucao = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ResponsavelId = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true),
                    RegistradoPor = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DevolucoesGarrafao", x => x.Id);
                    table.CheckConstraint("CK_Devolucao_Quantidade", "Quantidade > 0");
                    table.ForeignKey(
                        name: "FK_DevolucoesGarrafao_EmprestimosGarrafao_EmprestimoId",
                        column: x => x.EmprestimoId,
                        principalTable: "EmprestimosGarrafao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesGarrafao_EmprestimoId",
                table: "DevolucoesGarrafao",
                column: "EmprestimoId");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesGarrafao_IdSincronizacao",
                table: "DevolucoesGarrafao",
                column: "IdSincronizacao",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmprestimosGarrafao_ClienteId_ProdutoId_Saldo",
                table: "EmprestimosGarrafao",
                columns: new[] { "ClienteId", "ProdutoId", "Saldo" });

            migrationBuilder.CreateIndex(
                name: "IX_EmprestimosGarrafao_IdSincronizacao",
                table: "EmprestimosGarrafao",
                column: "IdSincronizacao",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmprestimosGarrafao_ProdutoId",
                table: "EmprestimosGarrafao",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_EmprestimosGarrafao_VendaId_ProdutoId",
                table: "EmprestimosGarrafao",
                columns: new[] { "VendaId", "ProdutoId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DevolucoesGarrafao");

            migrationBuilder.DropTable(
                name: "EmprestimosGarrafao");
        }
    }
}
