// Compila os programas pequenos do instalador para o .NET Framework 4.8 que ja vem no Windows, com o compilador do SDK instalado aqui.
const { execFileSync } = require('child_process'), fs = require('fs'), path = require('path');
const FW = 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319', SDKS = 'C:/Program Files/dotnet/sdk', aqui = f => path.join(__dirname, f);
const sdk = fs.readdirSync(SDKS).filter(v => /^10\./.test(v)).sort((a, b) => a.localeCompare(b, undefined, { numeric: true })).pop();
function csc(saida, fontes, { alvo = 'exe', manifesto, refs = [], defs = '', icone } = {}) {
  const r = ['mscorlib', 'System', 'System.Core', 'Microsoft.CSharp', ...refs].map(x => '/r:' + (fs.existsSync(`${FW}/${x}.dll`) ? `${FW}/${x}.dll` : `${FW}/WPF/${x}.dll`));
  try {
    execFileSync('dotnet', [`${SDKS}/${sdk}/Roslyn/bincore/csc.dll`, '/nologo', '/noconfig', '/nostdlib+', '/langversion:latest', '/optimize+', '/deterministic', '/platform:x64', '/warn:3', '/nowarn:1701,1702', '/codepage:65001',
      `/target:${alvo}`, `/out:${saida}`, ...(manifesto ? [`/win32manifest:${aqui(manifesto)}`] : []), ...(icone ? [`/win32icon:${icone}`] : []), ...(defs ? [`/define:${defs}`] : []), ...r, ...fontes], { stdio: ['ignore', 'pipe', 'pipe'] });
  } catch (e) { throw new Error('compilacao falhou:\n' + e.stdout); }
}
exports.servico = saida => csc(saida, [aqui('src/Servico.cs')], { refs: ['System.ServiceProcess'], icone: aqui('netcontrolplus.ico') });
exports.instalador = (saida, teste) => csc(saida, ['Base', 'Pacote', 'Verificacoes', 'Etapas', 'Janela'].map(f => aqui(`src/${f}.cs`)), { alvo: 'winexe', manifesto: teste ? 'teste.manifest' : 'instalador.manifest', defs: teste ? 'TESTE' : '', icone: fs.existsSync(aqui('netcontrolplus.ico')) ? aqui('netcontrolplus.ico') : undefined,
  refs: ['System.Web.Extensions', 'System.IO.Compression', 'System.ServiceProcess', 'System.Security', 'System.Drawing', 'System.Xaml', 'PresentationCore', 'PresentationFramework', 'WindowsBase'] });
exports.trocarIcone = saida => csc(saida, [aqui('src/TrocarIcone.cs')]);
