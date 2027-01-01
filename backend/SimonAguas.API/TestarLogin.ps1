# Execute com a API local ativa no perfil https. Nao grava a senha em arquivo.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$api = [System.Net.Http.HttpClient]::new($handler)
$api.BaseAddress = [Uri]"https://localhost:7171/api/"
function Confirmar-RespostaSimon($resposta, $esperado, $etapa) {
    $codigo = [int]$resposta.StatusCode
    if ($codigo -ne $esperado) { throw "$etapa - esperado $esperado, recebido $codigo" }
    Write-Host "$etapa - HTTP $codigo"
}
function Obter-TokenSimon {
    $r = $api.GetAsync("autenticacao/csrf").GetAwaiter().GetResult()
    Confirmar-RespostaSimon $r 200 "Token"
    $obj = $r.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    if (!$obj.token) { throw "Token ausente" }
    $api.DefaultRequestHeaders.Add("X-CSRF-TOKEN", [string]$obj.token)
}
try {
    Confirmar-RespostaSimon ($api.GetAsync("clientes").GetAwaiter().GetResult()) 401 "Sem login"
    Obter-TokenSimon
    $segredo = Read-Host "Senha de simonaguas" -AsSecureString
    $json = @{ usuario = "simonaguas"; senha = ([System.Net.NetworkCredential]::new("", $segredo)).Password } | ConvertTo-Json
    $body = [System.Net.Http.StringContent]::new($json, [System.Text.Encoding]::UTF8, "application/json")
    $json = $null
    Confirmar-RespostaSimon ($api.PostAsync("autenticacao/login", $body).GetAwaiter().GetResult()) 204 "Login"
    [void]$api.DefaultRequestHeaders.Remove("X-CSRF-TOKEN")
    Confirmar-RespostaSimon ($api.GetAsync("clientes").GetAwaiter().GetResult()) 200 "Com login"
    # Consultar histórico de vendas do cliente
    $resposta = $api.GetAsync("vendas?clienteId=2").GetAwaiter().GetResult()

    Confirmar-RespostaSimon $resposta 200 "Historico de vendas"

    $vendas = $resposta.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json

    $vendas | Format-Table id, dataVenda, dataPagamento, valorTotal, situacao

    Confirmar-RespostaSimon ($api.PostAsync("autenticacao/logout", $null).GetAwaiter().GetResult()) 400 "Logout sem token"
    Obter-TokenSimon
    Confirmar-RespostaSimon ($api.PostAsync("autenticacao/logout", $null).GetAwaiter().GetResult()) 204 "Logout com token"
    Confirmar-RespostaSimon ($api.GetAsync("clientes").GetAwaiter().GetResult()) 401 "Depois de sair"
} finally {
    $api.Dispose()
    if ($body) { $body.Dispose() }
    if ($segredo) { $segredo.Dispose() }
    $json = $null
}
