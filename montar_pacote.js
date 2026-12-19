// Junta o que o instalador leva, a partir do que esta neste computador (nada e baixado). Uso: node montar_pacote.js [pasta]
// Resultado: programa/ (tela), servidor/ (API + .NET proprio + tabelas), banco/ (PostgreSQL), regras-nfe/ (XSD oficiais) e manifesto.json (SHA-256 de tudo).
const fs = require('fs'), path = require('path'), { execFileSync } = require('child_process'), { createHash } = require('crypto');
const RAIZ = path.resolve(process.env.NCP_DESKTOP || path.join(__dirname, '../netcontrolplus-desktop')), SAIDA = path.resolve(process.argv[2] || path.join(RAIZ, '../NetControlPlus-dados/pacote'));
const NOVO = path.join(RAIZ, '../NetControlPlus-dados/baixados/dotnet/sdk').replace(/\\/g, '/');   // .NET oficial mais novo, baixado a parte
const DOTNET = process.env.NCP_DOTNET || (fs.existsSync(NOVO + '/dotnet.exe') ? NOVO : 'C:/Program Files/dotnet'), PG = 'C:/Program Files/PostgreSQL/18', XSD = path.join(RAIZ, '../NetControlPlus-dados/xsd-nfe');
const MINIMO_NET = [10, 0, 16];   // falhas CVE-2026-136570 e CVE-2026-128145 corrigidas a partir daqui
const copiar = (de, para, filtro) => fs.cpSync(de, para, { recursive: true, filter: filtro });
if (!/NetControlPlus-dados|pacote/.test(SAIDA)) throw new Error('pasta de saida inesperada: ' + SAIDA);
fs.rmSync(SAIDA, { recursive: true, force: true }); fs.mkdirSync(SAIDA, { recursive: true });

// programa (Electron): so os idiomas usados; o executavel com o nosso nome passa a rodar em modo instalado
const prog = path.join(SAIDA, 'programa'), el = path.join(RAIZ, 'frontend/node_modules/electron/dist');
copiar(el, prog, f => !/[\\/]locales[\\/](?!pt-BR|en-US)/.test(f) && !/default_app\.asar$/.test(f));
const exe = path.join(prog, 'NetControlPlus.exe'); fs.renameSync(path.join(prog, 'electron.exe'), exe);
// travas do Electron: desliga "rodar como Node", NODE_OPTIONS e --inspect, que deixariam outro programa usar o nosso executavel
const b = fs.readFileSync(exe), marca = Buffer.from('dL7pKGdnNz796PbbjQWNKmHXBZaB9tsX'), i = b.indexOf(marca);
if (i < 0 || b[i + 32] !== 1) throw new Error('travas do Electron nao encontradas');
const qtd = b[i + 33]; for (const n of [0, 2, 3]) if (n < qtd) b[i + 34 + n] = 0x30;
fs.writeFileSync(exe, b);
// icone proprio no executavel (atalhos, barra de tarefas, janela e lista de programas do Windows usam o dele)
const trocar = path.join(require('os').tmpdir(), 'ncp-TrocarIcone.exe'); require('./compilar').trocarIcone(trocar); execFileSync(trocar, [exe, path.join(__dirname, 'netcontrolplus.ico')], { stdio: ['ignore', 'pipe', 'inherit'] });
const app = path.join(prog, 'resources/app'); fs.mkdirSync(app, { recursive: true });
copiar(path.join(RAIZ, 'frontend/dist'), path.join(app, 'dist')); copiar(path.join(RAIZ, 'frontend/dist-electron'), path.join(app, 'dist-electron'));
const pj = require(path.join(RAIZ, 'frontend/package.json'));
fs.writeFileSync(path.join(app, 'package.json'), JSON.stringify({ name: pj.name, productName: pj.productName, version: pj.version, main: pj.main }));

// servidor da loja + .NET proprio (nao depende do que o cliente tem instalado)
const srv = path.join(SAIDA, 'servidor');
// NCP_INSTALADOR_CHAVES: arquivo com a saida do comando "chaves" da central; as chaves publicas vao gravadas no programa
const chavesArq = process.env.NCP_INSTALADOR_CHAVES || '', chaves = chavesArq ? Buffer.from(JSON.stringify(JSON.parse(fs.readFileSync(chavesArq, 'utf8')))).toString('base64') : '';
execFileSync(DOTNET + '/dotnet.exe', ['publish', path.join(RAIZ, 'backend/NetControlPlus.Api'), '-c', 'Release', '-o', srv, '-v', 'q', '--nologo', '-p:DebugType=none', '-p:UseAppHost=false', ...(chaves ? ['-p:NcpChaves=' + chaves] : [])], { stdio: ['ignore', 'pipe', 'inherit'] });
for (const f of fs.readdirSync(srv)) if (/^appsettings\..+\.json$|\.pdb$|^web\.config$/.test(f)) fs.rmSync(path.join(srv, f));
const versoes = fs.readdirSync(DOTNET + '/shared/Microsoft.AspNetCore.App').filter(v => /^10\.0\.\d+$/.test(v)).map(v => v.split('.').map(Number)).sort((a, c) => c[2] - a[2]), net = versoes[0], nv = net.join('.');
const seguro = net[2] >= MINIMO_NET[2];
fs.mkdirSync(srv + '/dotnet/host/fxr', { recursive: true }); fs.copyFileSync(DOTNET + '/dotnet.exe', srv + '/dotnet/dotnet.exe');
copiar(`${DOTNET}/host/fxr/${nv}`, `${srv}/dotnet/host/fxr/${nv}`); for (const p of ['Microsoft.NETCore.App', 'Microsoft.AspNetCore.App']) copiar(`${DOTNET}/shared/${p}/${nv}`, `${srv}/dotnet/shared/${p}/${nv}`);
copiar(path.join(RAIZ, 'database/migrations'), srv + '/tabelas'); fs.copyFileSync(path.join(RAIZ, 'database/seeds/base_inicial.sql'), srv + '/base_inicial.sql');

// banco de dados: so o necessario para rodar, copiar e restaurar
const bin = /^(postgres|initdb|pg_ctl|pg_dump|pg_restore|pg_isready|psql)\.exe$|^(icu|lib|zlib)[^/\\]*\.dll$/i;
fs.mkdirSync(SAIDA + '/banco/bin', { recursive: true }); for (const f of fs.readdirSync(PG + '/bin')) if (bin.test(f)) fs.copyFileSync(`${PG}/bin/${f}`, `${SAIDA}/banco/bin/${f}`);
for (const f of ['vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll']) if (fs.existsSync('C:/Windows/System32/' + f)) fs.copyFileSync('C:/Windows/System32/' + f, `${SAIDA}/banco/bin/${f}`);
copiar(PG + '/lib', SAIDA + '/banco/lib', f => !/\.lib$|pkgconfig|pgxs|plpython|plperl|pltcl|jit|bitcode/i.test(f)); copiar(PG + '/share', SAIDA + '/banco/share', f => !/[\\/](doc|man|contrib|locale[\\/](?!pt_BR))([\\/]|$)/.test(f.slice(PG.length)));
fs.copyFileSync(PG + '/server_license.txt', SAIDA + '/banco/LICENCA-PostgreSQL.txt');
copiar(XSD, SAIDA + '/regras-nfe');

// servico do Windows (compilado para o .NET Framework do proprio Windows)
require('./compilar').servico(srv + '/NetControlPlus.Servico.exe');
const versaoApi = (/<Version>([\d.]+)</.exec(fs.readFileSync(path.join(RAIZ, 'backend/NetControlPlus.Api/NetControlPlus.Api.csproj'), 'utf8')) || [, '1.0.0'])[1];

const arquivos = {}; let total = 0;
(function anda(d) { for (const f of fs.readdirSync(d, { withFileTypes: true })) { const p = path.join(d, f.name); if (f.isDirectory()) anda(p); else { const c = fs.readFileSync(p); total += c.length; arquivos[path.relative(SAIDA, p).replace(/\\/g, '/')] = createHash('sha256').update(c).digest('hex'); } } })(SAIDA);
fs.writeFileSync(SAIDA + '/manifesto.json', JSON.stringify({ versao: pj.version, servidor: versaoApi, central: process.env.NCP_INSTALADOR_CENTRAL || '', chaves: !!chaves, dotnet: nv, distribuir: seguro, criado: new Date().toISOString(), arquivos }));
console.log(`pacote: ${Object.keys(arquivos).length} arquivos, ${total / 1048576 | 0} MB, .NET ${nv}${seguro ? '' : ' (SO PARA TESTE: falta o .NET 10.0.16)'}`);
