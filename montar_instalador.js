// Gera o instalador: NetControlPlus-Instalador.exe (pede administrador) e, com "teste", NetControlPlus-Instalador-teste.exe (pasta separada, sem mexer no Windows).
// Antes: node montar_pacote.js. Uso: node montar_instalador.js [teste]
const fs = require('fs'), path = require('path'), { execFileSync } = require('child_process'), { instalador } = require('./compilar');
const DADOS = path.resolve(__dirname, '../NetControlPlus-dados'), PACOTE = path.join(DADOS, 'pacote'), ZIP = path.join(DADOS, 'pacote.zip'), teste = process.argv[2] === 'teste';
const m = JSON.parse(fs.readFileSync(path.join(PACOTE, 'manifesto.json')));
if (!teste && (!m.distribuir || !m.central || !m.chaves)) { console.error('NAO GERADO: ' + [!m.chaves && 'faltam as chaves publicas da central (NCP_INSTALADOR_CHAVES)', !m.distribuir && `o pacote leva o .NET ${m.dotnet}, com falhas conhecidas (precisa do 10.0.16)`, !m.central && 'falta o endereco do servidor central (NCP_INSTALADOR_CENTRAL)'].filter(Boolean).join('; ')); process.exit(1); }
if (!fs.existsSync(ZIP) || fs.statSync(ZIP).mtimeMs < fs.statSync(path.join(PACOTE, 'manifesto.json')).mtimeMs) { fs.rmSync(ZIP, { force: true }); execFileSync('C:/Windows/System32/tar.exe', ['-a', '-cf', ZIP, '-C', PACOTE, 'manifesto.json', 'programa', 'servidor', 'banco', 'regras-nfe']); }
const saida = path.join(DADOS, teste ? 'NetControlPlus-Instalador-teste.exe' : 'NetControlPlus-Instalador.exe'); instalador(saida, teste);
const t = fs.statSync(ZIP).size, fim = Buffer.alloc(16); fim.writeBigInt64LE(BigInt(t)); fim.write('NCPPACOT', 8, 'ascii');
const f = fs.openSync(saida, 'a'), z = fs.openSync(ZIP, 'r'), b = Buffer.alloc(1 << 22); let l; while ((l = fs.readSync(z, b)) > 0) fs.writeSync(f, b, 0, l); fs.writeSync(f, fim); fs.closeSync(f); fs.closeSync(z);
console.log(path.basename(saida), (fs.statSync(saida).size / 1048576 | 0) + ' MB');
