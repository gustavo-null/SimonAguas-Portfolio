using MySql.Data.MySqlClient;

namespace SimonAguas.API.Dados;

public static class BancoPortfolio
{
    public static void Validar(string conexao)
    {
        var config = new MySqlConnectionStringBuilder(conexao);
        if (config.Database != "simon_aguas_portfolio" ||
            config.Server.Trim().ToLowerInvariant() is not ("localhost" or "127.0.0.1" or "::1") ||
            config.Port != 3306)
            throw new InvalidOperationException("Portfólio: use exclusivamente MySQL local na porta 3306 e o banco simon_aguas_portfolio.");
    }
}
