using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimonAguas.API.Migracoes
{
    /// <inheritdoc />
    public partial class AdicionarConsumoGemini : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConsumosGemini",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    DiaCota = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    RequisicoesHoje = table.Column<int>(type: "int", nullable: false),
                    RequisicoesRecentesJson = table.Column<string>(type: "longtext", nullable: false),
                    Versao = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsumosGemini", x => x.Id);
                    table.CheckConstraint("CK_ConsumoGemini_IdGlobal", "Id = 1");
                    table.CheckConstraint("CK_ConsumoGemini_Quantidade", "RequisicoesHoje >= 0");
                    table.CheckConstraint("CK_ConsumoGemini_Versao", "Versao >= 0");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.InsertData(
                table: "ConsumosGemini",
                columns: new[] { "Id", "DiaCota", "RequisicoesHoje", "RequisicoesRecentesJson", "Versao" },
                values: new object[] { 1, "0001-01-01", 0, "[]", 0L });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsumosGemini");
        }
    }
}
