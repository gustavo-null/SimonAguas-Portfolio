# Testes de autenticação, CSRF e validação HTTP. Somente a API HTTPS local.
# Não envia uma venda completa nem um pagamento para uma venda cadastrada.
param([Parameter(Mandatory=$true)][string]$Usuario)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$api = [System.Net.Http.HttpClient]::new($handler)
$api.BaseAddress = [Uri]'https://localhost:7171/api/'
$api.Timeout = [TimeSpan]::FromSeconds(30)

function Obter-TokenSimon {
    $resposta = $api.GetAsync('autenticacao/csrf').GetAwaiter().GetResult()
    try {
        if ([int]$resposta.StatusCode -ne 200) {
            throw "Falha ao obter token. HTTP $([int]$resposta.StatusCode)"
        }
        $obj = $resposta.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
        if ([string]::IsNullOrWhiteSpace($obj.token)) { throw 'Token CSRF ausente.' }
        return [string]$obj.token
    } finally {
        $resposta.Dispose()
    }
}

function Testar-PostSimon($etapa, $rota, $dados, $token, $esperado, $marcador = '') {
    $req = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, [Uri]::new($api.BaseAddress, $rota))
    $resp = $null
    try {
        if ($token) { $req.Headers.Add('X-CSRF-TOKEN', [string]$token) }
        $json = ConvertTo-Json -InputObject $dados -Depth 6 -Compress
        $req.Content = [System.Net.Http.StringContent]::new($json, [System.Text.Encoding]::UTF8, 'application/json')
        $json = $null
        $resp = $api.SendAsync($req).GetAwaiter().GetResult()
        $codigo = [int]$resp.StatusCode
        if ($codigo -ne $esperado) {
            throw "$etapa - esperado HTTP $esperado, recebido HTTP $codigo."
        }
        if ($marcador) {
            $texto = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            if ($token) {
                if (!$texto.Contains($marcador)) { throw "$etapa - resposta inesperada do controller." }
            } elseif ($texto.Contains($marcador)) {
                throw "$etapa - a requisição chegou ao controller sem token."
            }
        }
        Write-Host "OK - $etapa - HTTP $codigo"
    } finally {
        if ($resp) { $resp.Dispose() }
        $req.Dispose()
        $json = $null
    }
}

# Compara a carga com as rotas online sem imprimir os dados dos clientes.
function Conferir-ListaSimon($rota, $lista, $campos) {
    $resp = $api.GetAsync($rota).GetAwaiter().GetResult()
    try {
        if ([int]$resp.StatusCode -ne 200) { throw "Falha ao consultar $rota." }
        $online = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
        $indice = @{}
        foreach ($linha in $online) {
            $indice.Add([int]$linha.id, $linha)
        }
        if ($lista.Count -ne $indice.Count) { throw "Quantidade divergente em $rota." }
        foreach ($linha in $lista) {
            $id = [int]$linha.id
            if (!$indice.ContainsKey($id)) { throw "ID ausente ou repetido em $rota." }
            $original = $indice[$id]
            foreach ($campo in $campos) {
                if ($null -eq $linha.PSObject.Properties[$campo] -or $linha.$campo -cne $original.$campo) {
                    throw "Campo $campo divergente em $rota."
                }
            }
            $indice.Remove($id)
        }
        Write-Host "OK - $rota - $($lista.Count) registros conferidos"
    } finally {
        $resp.Dispose()
    }
}

function Testar-DadosSimon($etapa, $esperado) {
    $resp = $api.GetAsync('sincronizacao/dados').GetAwaiter().GetResult()
    try {
        $codigo = [int]$resp.StatusCode
        if ($codigo -ne $esperado) {
            throw "$etapa - esperado HTTP $esperado, recebido HTTP $codigo."
        }
        Write-Host "OK - $etapa - HTTP $codigo"
        if ($codigo -ne 200) { return }
        if (!$resp.Headers.CacheControl.NoStore) { throw 'Faltou Cache-Control no-store.' }
        $dados = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
        if ($dados.versao -ne 1 -or !$dados.geradoEmUtc) { throw 'Carga incompleta.' }
        foreach ($nome in @('clientes', 'produtos', 'contasReceber', 'emprestimos')) {
            if ($dados.$nome -isnot [array]) { throw "Lista inválida - $nome." }
        }
        Conferir-ListaSimon 'clientes' $dados.clientes @('idSincronizacao','nome','telefone','endereco','pontoReferencia')
        Conferir-ListaSimon 'produtos' $dados.produtos @('idSincronizacao','nome','precoTroca','precoCompleto','controlaEstoque')
        Conferir-ListaSimon 'emprestimos' $dados.emprestimos @('idSincronizacao','clienteId','produtoId','quantidade','saldo','nomeProduto')
        Conferir-ListaSimon 'contasreceber' $dados.contasReceber @('idSincronizacao','vendaId','clienteId','tipoPendencia','valorTotal','valorRecebido','saldoPendente')
        foreach ($conta in $dados.contasReceber) {
            if ($conta.saldoPendente -le 0 -or !$conta.vendaIdSincronizacao -or
                ([guid]$conta.vendaIdSincronizacao -eq [guid]::Empty)) {
                throw 'Conta sem saldo ou sem identificador da venda.'
            }
        }
        if ($dados.contasReceber.Count -gt 0) {
            $exemplo = $dados.contasReceber[0]
            $r = $api.GetAsync("vendas/$($exemplo.vendaId)").GetAwaiter().GetResult()
            try {
                if ([int]$r.StatusCode -ne 200) { throw 'Não foi possível conferir a venda.' }
                $origem = $r.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
                if ($origem.idSincronizacao -ne $exemplo.vendaIdSincronizacao) {
                    throw 'A chave do pagamento não corresponde à venda original.'
                }
                Write-Host 'OK - Chave da primeira venda pendente conferida'
            } finally {
                $r.Dispose()
            }
        }
        Write-Host 'OK - Carga offline e cabeçalho no-store conferidos'
    } finally {
        $resp.Dispose()
    }
}

$chave = [guid]::NewGuid().ToString()
$instante = [DateTimeOffset]::UtcNow.ToString('o')
$rotaVenda = 'sincronizacao/vendas'
$rotaPix = "sincronizacao/vendas/$chave/pagamentos"
# Sem preço unitário esperado e sem forma de pagamento ou pendência.
# A rota rejeita antes de chamar o serviço de venda.
$venda = @{
    idSincronizacao = $chave
    vaziosDevolvidos = 0
    dataVenda = $instante
    clienteId = 2147483647
    itens = @(@{produtoId = 2147483647; modalidade = 1; quantidade = 1})
}
# O GUID de venda gerado acima não foi cadastrado.
$pix = @{
    idSincronizacao = [guid]::NewGuid().ToString()
    formaPagamento = 2
    valor = 15
    dataPagamento = $instante
}
$rotaBaixa = 'sincronizacao/emprestimos/devolucoes'
$rotaPapel = 'sincronizacao/emprestimos/anotacoes'
$papel = @{idSincronizacao = [guid]::Empty.ToString(); clienteId = 1; produtoId = 1; quantidade = 0}
$baixa = @{
    idSincronizacao = [guid]::NewGuid().ToString()
    vendaIdSincronizacao = $chave
    clienteId = 2147483647
    produtoId = 2147483647
    quantidade = 1
    saldoEsperado = 1
    dataDevolucao = [DateTimeOffset]::UtcNow.AddMinutes(-2).ToString('o')
}
$marcadorVenda = 'registrado no celular para cada item'
$marcadorPix = 'venda_nao_sincronizada'
$senha = $login = $csrf = $null
$entrou = $false
try {
    Testar-PostSimon 'Anotação sem login' $rotaPapel $papel $null 401
    Testar-PostSimon 'Devolução sem login' $rotaBaixa $baixa $null 401
    Testar-DadosSimon 'Dados sem login' 401
    Testar-PostSimon 'Venda sem login' $rotaVenda $venda $null 401
    Testar-PostSimon 'Pix sem login' $rotaPix $pix $null 401
    $csrf = Obter-TokenSimon
    $senha = Read-Host "Senha de $Usuario" -AsSecureString
    if ($senha.Length -eq 0) { throw 'Senha vazia. Teste cancelado.' }
    $login = @{usuario = $Usuario; senha = ([System.Net.NetworkCredential]::new('', $senha)).Password}
    Testar-PostSimon 'Login' 'autenticacao/login' $login $csrf 204
    $entrou = $true
    $login.Clear()
    $senha.Dispose()
    $senha = $null
    $csrf = Obter-TokenSimon

    Testar-DadosSimon 'Dados com login' 200
    Testar-PostSimon 'Devolução sem token' $rotaBaixa $baixa $null 400 'origem_pendente'
    Testar-PostSimon 'Anotação sem token' $rotaPapel $papel $null 400 'conferir_operacao'
    Testar-PostSimon 'Anotação inválida' $rotaPapel $papel $csrf 400 'conferir_operacao'
    Testar-PostSimon 'Devolução antes da venda' $rotaBaixa $baixa $csrf 409 'origem_pendente'
    Testar-PostSimon 'Venda sem token' $rotaVenda $venda $null 400 $marcadorVenda
    Testar-PostSimon 'Pix sem token' $rotaPix $pix $null 400 $marcadorPix
    Testar-PostSimon 'Venda com token, mas sem preço' $rotaVenda $venda $csrf 400 $marcadorVenda
    Testar-PostSimon 'Pix com token, venda ainda não enviada' $rotaPix $pix $csrf 409 $marcadorPix

    Testar-PostSimon 'Logout' 'autenticacao/logout' @{} $csrf 204
    $entrou = $false
    Testar-PostSimon 'Devolução após logout' $rotaBaixa $baixa $null 401
    Testar-PostSimon 'Anotação após logout' $rotaPapel $papel $null 401
    Testar-DadosSimon 'Dados após logout' 401
    Testar-PostSimon 'Venda depois de sair' $rotaVenda $venda $null 401
    Testar-PostSimon 'Pix depois de sair' $rotaPix $pix $null 401
    Write-Host 'Testes HTTP da sincronização e dos dados offline aprovados.'
} finally {
    if ($null -ne $login) { $login.Clear() }
    if ($senha) { $senha.Dispose() }
    if ($entrou) {
        try {
            $csrf = Obter-TokenSimon
            Testar-PostSimon 'Encerrar sessão de teste' 'autenticacao/logout' @{} $csrf 204
        } catch { Write-Warning 'Não foi possível confirmar o logout da sessão de teste.' }
    }
    $csrf = $null
    $api.Dispose()
}
