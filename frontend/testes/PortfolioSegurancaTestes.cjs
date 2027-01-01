const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const raiz = path.join(__dirname, '../..');
const ler = arquivo => fs.readFileSync(path.join(raiz, arquivo), 'utf8');

test('Configuração demonstrativa não contém conexão ativa ou chave de IA', () => {
  const exemplo = JSON.parse(ler('docs/appsettings.Example.json'));
  assert.match(exemplo.ConnectionStrings.ConexaoPadrao, /Database=simon_aguas_portfolio;/);
  assert.equal(exemplo.Gemini.ApiKey, '');
  for (const arquivo of ['appsettings.json', 'appsettings.Development.json']) {
    const config = JSON.parse(ler('backend/SimonAguas.API/' + arquivo));
    assert.equal(config.ConnectionStrings, undefined);
    assert.equal(config.Gemini?.ApiKey, undefined);
  }
});

test('Inicialização exige banco demo e usa cookies próprios', () => {
  const programa = ler('backend/SimonAguas.API/Program.cs');
  assert.match(programa, /BancoPortfolio\.Validar\(conexao\)/);
  assert.match(programa, /__Host-SimonAguasPortfolio\.Auth/);
  assert.match(programa, /__Host-SimonAguasPortfolio\.Csrf/);
  assert.match(programa, /popular-demo/);
});

test('PWA sinaliza demonstração e possui todos os assets declarados', () => {
  const manifesto = JSON.parse(ler('frontend/public/manifest.json'));
  assert.match(manifesto.name, /Portfólio/);
  assert.match(ler('frontend/public/index.html'), /somente dados fictícios/);
  const arquivos = ler('frontend/public/sw.js').match(/const ASSETS = (\[.*?\]);/)[1];
  const assets = [...arquivos.matchAll(/'([^']+)'/g)].map(m => m[1]);
  for (const a of [...assets, ...manifesto.icons.map(i => i.src)]) {
    assert.equal(fs.existsSync(path.join(raiz, 'frontend/public', a)), true);
  }
});
