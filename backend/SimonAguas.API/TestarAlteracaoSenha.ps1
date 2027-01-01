# Execute no PowerShell, com a API local no perfil https.
# Por padrão só verifica as proteções. -Alterar troca a senha de verdade.
param([switch]$Alterar)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

function Nova-SessaoSimon {
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $cliente = [System.Net.Http.HttpClient]::new($handler)
    $cliente.BaseAddress = [Uri]'https://localhost:7171/api/autenticacao/'
    return $cliente
}

function Testar-RespostaSimon($cliente, $rota, $dados, $esperado, $etapa, $motivo = $null) {
    $corpo = $null
    $resposta = $null
    try {
        if ($null -eq $dados) {
            $resposta = $cliente.GetAsync($rota).GetAwaiter().GetResult()
        } else {
            $json = ConvertTo-Json -InputObject $dados -Compress
            $corpo = [System.Net.Http.StringContent]::new($json, [System.Text.Encoding]::UTF8, 'application/json')
            $resposta = $cliente.PostAsync($rota, $corpo).GetAwaiter().GetResult()
        }
        $codigo = [int]$resposta.StatusCode
        if ($codigo -ne $esperado) {
            throw "$etapa - esperado $esperado, recebido $codigo. Interrompendo o teste."
        }
        if ($motivo) {
            $texto = $resposta.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            if ($motivo -eq 'csrf') {
                if ($texto -match 'ConfirmacaoNovaSenha') { throw 'A requisição sem token chegou à validação do formulário.' }
            } elseif ($texto -notmatch $motivo) {
                throw "$etapa - resposta de validação inesperada."
            }
        }
        Write-Host "$etapa - HTTP $codigo"
        if ($rota -eq 'csrf') {
            $obj = $resposta.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
            if (!$obj.token) { throw 'Token ausente.' }
            $cliente.DefaultRequestHeaders.Add('X-CSRF-TOKEN', [string]$obj.token)
        }
    } finally {
        if ($resposta) { $resposta.Dispose() }
        if ($corpo) { $corpo.Dispose() }
        $json = $null
    }
}

function Atualizar-TokenSimon($cliente) {
    [void]$cliente.DefaultRequestHeaders.Remove('X-CSRF-TOKEN')
    Testar-RespostaSimon $cliente 'csrf' $null 200 'Token'
}

function Entrar-Simon($cliente, $segredo) {
    Atualizar-TokenSimon $cliente
    $dados = @{ usuario = 'simonaguas'; senha = ([System.Net.NetworkCredential]::new('', $segredo)).Password }
    try {
        Testar-RespostaSimon $cliente 'login' $dados 204 'Login'
    } finally {
        $dados.Clear()
        [void]$cliente.DefaultRequestHeaders.Remove('X-CSRF-TOKEN')
    }
    Testar-RespostaSimon $cliente 'sessao' $null 200 'Sessão ativa'
}

function Sair-Simon($cliente) {
    Atualizar-TokenSimon $cliente
    Testar-RespostaSimon $cliente 'logout' @{} 204 'Logout'
}

$api = Nova-SessaoSimon
$outra = $atual = $nova = $confirmacao = $dados = $null
try {
    if (!$Alterar) {
        Testar-RespostaSimon $api 'alterar-senha' @{} 401 'Sem login'
    }
    $atual = Read-Host 'Senha atual de simonaguas' -AsSecureString
    Entrar-Simon $api $atual

    if (!$Alterar) {
        # A confirmação divergente impede a troca mesmo se o filtro CSRF falhar.
        $dados = @{ senhaAtual = ([System.Net.NetworkCredential]::new('', $atual)).Password
                    novaSenha = 'x'; confirmacaoNovaSenha = 'y' }
        Testar-RespostaSimon $api 'alterar-senha' $dados 400 'Sem token' 'csrf'
        Atualizar-TokenSimon $api
        Testar-RespostaSimon $api 'alterar-senha' $dados 400 'Confirmação diferente' 'ConfirmacaoNovaSenha'
        $dados.novaSenha = $dados.senhaAtual
        $dados.confirmacaoNovaSenha = $dados.senhaAtual
        Testar-RespostaSimon $api 'alterar-senha' $dados 400 'Senha repetida' 'Escolha uma senha diferente'
        $dados.novaSenha = 'x'
        $dados.confirmacaoNovaSenha = 'x'
        Testar-RespostaSimon $api 'alterar-senha' $dados 400 'Senha curta' 'a 128 caracteres'
        $dados.Clear()
        Testar-RespostaSimon $api 'sessao' $null 200 'Sessão preservada'
        Sair-Simon $api
        Write-Host 'Testes concluídos sem trocar a senha.'
        return
    }

    Write-Host 'Este modo troca a senha de simonaguas e encerra as sessões em todos os aparelhos.'
    if ((Read-Host 'Digite TROCAR para continuar') -cne 'TROCAR') {
        Sair-Simon $api
        return
    }
    $nova = Read-Host 'Nova senha' -AsSecureString
    $confirmacao = Read-Host 'Repita a nova senha' -AsSecureString
    $dados = @{
        senhaAtual = ([System.Net.NetworkCredential]::new('', $atual)).Password
        novaSenha = ([System.Net.NetworkCredential]::new('', $nova)).Password
        confirmacaoNovaSenha = ([System.Net.NetworkCredential]::new('', $confirmacao)).Password
    }
    if (![string]::Equals($dados.novaSenha, $dados.confirmacaoNovaSenha, [StringComparison]::Ordinal)) {
        Sair-Simon $api
        throw 'A confirmação não confere. Operação cancelada.'
    }
    $outra = Nova-SessaoSimon
    Entrar-Simon $outra $atual
    Atualizar-TokenSimon $api
    Testar-RespostaSimon $api 'alterar-senha' $dados 204 'Alteração da senha'
    Write-Host 'Senha alterada. A nova senha já está valendo.'
    $dados.Clear()
    [void]$api.DefaultRequestHeaders.Remove('X-CSRF-TOKEN')
    Testar-RespostaSimon $api 'sessao' $null 401 'Sessão atual encerrada'
    Testar-RespostaSimon $outra 'sessao' $null 401 'Outra sessão revogada'
    Entrar-Simon $api $nova
    Sair-Simon $api
    Write-Host 'Novo login confirmado e teste concluído.'
} finally {
    if ($null -ne $dados) { $dados.Clear() }
    if ($atual) { $atual.Dispose() }
    if ($nova) { $nova.Dispose() }
    if ($confirmacao) { $confirmacao.Dispose() }
    if ($outra) { $outra.Dispose() }
    $api.Dispose()
}
