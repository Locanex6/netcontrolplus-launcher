using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace Instalador
{
    public class Item
    {
        public string Nome, Detalhe = "", Fazer = ""; public Estado Estado = Estado.Espera; public int Andamento;
        public Func<Item, Estado> Conferir; public Action Desfazer;
        public Item(string nome, Func<Item, Estado> f, Action desfazer = null) { Nome = nome; Conferir = f; Desfazer = desfazer; }
    }

    public partial class Motor : IDisposable
    {
        public readonly Escolhas E; public readonly Pacote P; public readonly Relatorio R; public Action Mudou = () => { };
        public readonly string Exe; public bool JaInstalado; private byte[] _cert; private string _host;
        private readonly List<string> _segredos = new List<string>();

        public Motor(Escolhas e, string exe) { E = e; Exe = exe; P = Pacote.Abrir(exe); R = new Relatorio(() => _segredos.Concat(new[] { E.Senha, E.Chave, (E.Chave ?? "").Replace("-", "") })); if (E.Central == "") E.Central = P.Manifesto.Texto("central"); }
        public void Dispose() { P.Dispose(); }
        private string Em(params string[] p) { return Path.Combine(new[] { E.Pasta }.Concat(p).ToArray()); }

        public static bool Admin { get { using (var i = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(i).IsInRole(WindowsBuiltInRole.Administrator); } }

        public List<Item> Verificacoes()
        {
            var l = new List<Item>
            {
                new Item("Windows 10 ou 11, 64 bits", i =>
                {
                    int numero; using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)) using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber")), out numero);
                    if (!Environment.Is64BitOperatingSystem || numero < 17763) throw new Problema("Este Windows é antigo demais para o programa.", "Atualize para o Windows 10 (versão 1809) ou mais novo, de 64 bits.");
                    return Estado.Ok;
                }),
                new Item("Permissão de administrador", i => Admin || E.Teste ? Estado.Ok : throw new Problema("O instalador está sem permissão de administrador.", "Feche, clique com o botão direito no instalador e escolha Executar como administrador.")),
                new Item("Pasta " + E.Pasta, i => Pasta(i, E.Pasta, "do programa")),
            };
            if (E.Servidor) l.Add(new Item("Pasta das cópias de segurança", i => Pasta(i, E.Copias, "das cópias")));
            l.Add(new Item("Espaço em disco", i =>
            {
                var livre = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(E.Pasta))).AvailableFreeSpace; var precisa = P.Tamanho * 2 + (E.Servidor ? 2L << 30 : 0);
                if (livre < precisa) throw new Problema("Falta espaço no disco: há " + Giga(livre) + " e são precisos " + Giga(precisa) + ".", "Esvazie a Lixeira ou apague arquivos grandes que não usa e verifique de novo.");
                i.Detalhe = Giga(livre) + " livres"; return Estado.Ok;
            }));
            l.Add(new Item("Arquivos do instalador íntegros", i => { var ruim = P.Conferir(n => { i.Andamento = n; Mudou(); }); if (ruim != null) { R.Linha("arquivo diferente no pacote: " + ruim); throw new Problema("O instalador chegou estragado.", "Baixe o instalador de novo. Se repetir, desligue o antivírus só durante o download."); } return Estado.Ok; }));
            l.Add(new Item("Programa fechado", i =>
            {
                var abertos = System.Diagnostics.Process.GetProcessesByName("NetControlPlus").Where(p => { try { return p.MainModule.FileName.StartsWith(E.Pasta + "\\programa", StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }).ToList();
                if (abertos.Count == 0) return Estado.Ok;
                // pede para fechar como a pessoa faria; nunca encerra a forca, porque pode haver uma venda aberta
                abertos.ForEach(p => p.CloseMainWindow()); if (abertos.All(p => p.WaitForExit(5000))) { i.Detalhe = "O programa estava aberto e foi fechado."; return Estado.Resolvido; }
                throw new Problema("O NetControlPlus está aberto neste computador.", "Termine a venda, feche o programa e verifique de novo.");
            }));
            if (E.Servidor) Servidor(l); else Caixa(l);
            l.Add(new Item("Data e hora do Windows", i =>
            {
                var a = Maquina.Atraso(); if (a == null) { i.Fazer = "Confira se a hora do Windows está certa: hora errada faz a SEFAZ recusar a nota."; i.Detalhe = "Sem resposta da hora oficial."; return Estado.Aviso; }
                var min = Math.Abs(a.Value.TotalMinutes); if (min < 2) return Estado.Ok;
                var quanto = min < 120 ? Math.Round(min) + " minutos" : Math.Round(min / 60) + " horas";
                if (!E.Teste && Maquina.AcertarHora(DateTime.UtcNow + a.Value)) { i.Detalhe = "O relógio estava " + quanto + (a.Value > TimeSpan.Zero ? " atrasado" : " adiantado") + ". Hora acertada pela internet."; return Estado.Resolvido; }
                throw new Problema("O relógio está " + quanto + (a.Value > TimeSpan.Zero ? " atrasado." : " adiantado.") + " A nota fiscal seria recusada.", "Clique com o botão direito no relógio do Windows, escolha Ajustar data e hora e ligue o ajuste automático.");
            }));
            return l;
        }

        private static string Giga(long b) { return (b / 1073741824.0).ToString("0.0") + " GB"; }

        private Estado Pasta(Item i, string p, string qual)
        {
            string cheio; try { cheio = Path.GetFullPath(p); } catch (Exception) { throw new Problema("O caminho da pasta " + qual + " não é válido.", "Use um caminho como C:\\NetControlPlus."); }
            if (!Regex.IsMatch(p, @"^[A-Za-z]:\\[^<>:""/|?*%!&^]+$") || cheio.Length > 80) throw new Problema("O caminho da pasta " + qual + " não é válido.", "Use um caminho curto, como C:\\NetControlPlus.");
            var d = new DriveInfo(Path.GetPathRoot(cheio));
            if (!d.IsReady || d.DriveType != DriveType.Fixed) throw new Problema("A pasta " + qual + " está num pendrive, na rede ou num disco desligado.", "Escolha uma pasta de um disco deste computador.");
            if (!d.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase) && !d.DriveFormat.Equals("ReFS", StringComparison.OrdinalIgnoreCase)) throw new Problema("O disco " + d.Name + " não guarda permissões de acesso (" + d.DriveFormat + ").", "Escolha uma pasta no disco C:.");
            foreach (var proibida in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
                if (cheio.StartsWith(proibida, StringComparison.OrdinalIgnoreCase)) throw new Problema("Esta pasta é do Windows.", "Use C:\\NetControlPlus.");
            if (qual == "do programa" && Directory.Exists(cheio) && Directory.EnumerateFileSystemEntries(cheio).Any() && !File.Exists(Path.Combine(cheio, "instalacao.json")) && !File.Exists(Path.Combine(cheio, "config", "loja.json"))
                && Directory.EnumerateFileSystemEntries(cheio).Any(x => !x.Equals(Path.GetFullPath(E.Copias), StringComparison.OrdinalIgnoreCase) && !x.EndsWith("\\registros"))) throw new Problema("A pasta " + p + " já tem arquivos de outro programa.", "Escolha outra pasta. Nada foi apagado.");
            var nova = !Directory.Exists(cheio);
            try { Directory.CreateDirectory(cheio); var t = Path.Combine(cheio, "teste-" + Guid.NewGuid().ToString("N") + ".tmp"); File.WriteAllText(t, "ok"); if (File.ReadAllText(t) != "ok") throw new IOException(); File.Delete(t); }
            catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { throw new Problema("Não foi possível gravar na pasta " + qual + ".", "Verifique se o disco está cheio ou protegido, ou escolha outra pasta."); }
            if (nova) { _criadas.Add(cheio); i.Detalhe = "A pasta não existia e foi criada."; return Estado.Resolvido; }
            return Estado.Ok;
        }
        private readonly List<string> _criadas = new List<string>();

        private void Servidor(List<Item> l)
        {
            l.Add(new Item("Portas e outros bancos de dados", i =>
            {
                JaInstalado = File.Exists(Em("config", "loja.json"));
                var msg = new List<string>();
                if (JaInstalado) { var c = Json.Ler(File.ReadAllText(Em("config", "loja.json"))); E.PortaBanco = Convert.ToInt32(c["PortaBanco"]); E.PortaRede = Convert.ToInt32(c["PortaRede"]); i.Detalhe = "Instalação encontrada: os dados da loja serão mantidos."; return Estado.Ok; }
                if (!Maquina.PortaLivre(E.PortaLocal)) throw new Problema("A porta " + E.PortaLocal + " já está em uso por outro programa.", "Reinicie o computador e verifique de novo. Se repetir, envie o relatório ao suporte.");
                foreach (var banco in new[] { true, false })
                {
                    var p = banco ? E.PortaBanco : E.PortaRede; if (Maquina.PortaLivre(p)) continue;
                    var n = Enumerable.Range(p + 1, 40).FirstOrDefault(x => x != E.PortaBanco && x != E.PortaRede && x != E.PortaLocal && Maquina.PortaLivre(x)); if (n == 0) throw new Problema("Não há porta de rede livre.", "Reinicie o computador e verifique de novo.");
                    if (banco) E.PortaBanco = n; else E.PortaRede = n;
                    msg.Add("A porta " + p + " já estava em uso" + (banco ? " por outro banco de dados, que não será tocado" : "") + ". Usando a " + n + ".");
                }
                i.Detalhe = string.Join(" ", msg); return msg.Count > 0 ? Estado.Resolvido : Estado.Ok;
            }));
            if (!E.Teste) l.Add(new Item("Rede da loja", i =>
            {
                int c; var s = Maquina.Executar(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -Command \"(Get-NetConnectionProfile | Select-Object -ExpandProperty NetworkCategory) -join ','\"", out c, limite: 30000);
                if (s.Contains("Public")) { i.Detalhe = "O Windows está tratando a rede da loja como pública, e os caixas não vão achar este servidor."; i.Fazer = "Em Configurações, Rede e Internet, abra a conexão e marque Rede privada. Se a loja só tem este computador, ignore."; return Estado.Aviso; }
                return Estado.Ok;
            }));
            l.Add(new Item("Dados da loja", i =>
            {
                E.Cnpj = Regex.Replace(E.Cnpj ?? "", @"\D", ""); if (!CnpjCerto(E.Cnpj)) throw new Problema("O CNPJ não confere.", "Volte e digite os 14 números do CNPJ.");
                if (JaInstalado) return Estado.Ok;   // o servidor compara com a loja que ja existe
                if ((E.Nome ?? "").Trim().Length < 3) throw new Problema("Falta o nome da loja.", "Volte e preencha o nome.");
                if (!Regex.IsMatch(E.Uf ?? "", "^(AC|AL|AP|AM|BA|CE|DF|ES|GO|MA|MT|MS|MG|PA|PB|PR|PE|PI|RJ|RN|RS|RO|RR|SC|SP|SE|TO)$", RegexOptions.IgnoreCase)) throw new Problema("O estado não confere.", "Volte e escolha o estado na lista.");
                if (!Regex.IsMatch((E.Usuario ?? "").Trim(), "^[A-Za-z0-9]{3,10}$") || E.Usuario.Trim().Equals("SUPORTE", StringComparison.OrdinalIgnoreCase)) throw new Problema("O usuário precisa ter de 3 a 10 letras ou números.", "Volte e escolha outro usuário.");
                var s = (E.Senha ?? "").ToUpperInvariant().Trim(); if (s.Length < 6 || s.Length > 10 || s.Distinct().Count() < 3 || s == E.Usuario.Trim().ToUpperInvariant()) throw new Problema("A senha precisa ter de 6 a 10 letras ou números e não pode ser fácil.", "Volte e escolha outra senha.");
                return Estado.Ok;
            }));
            l.Add(new Item("Internet e servidor central", i =>
            {
                if (E.Central == "") { i.Detalhe = "Este instalador é de teste e não tem o endereço do servidor central."; i.Fazer = "A ativação pode ser feita depois, dentro do programa."; return Estado.Aviso; }
                try { int s; var r = Rede.Pedir(E.Central.TrimEnd('/') + "/api/saude", "GET", null, null, null, out s, 12000); if (s == 200 && r.Sim("ok")) { _central = true; return Estado.Ok; } } catch (WebException) { }
                i.Detalhe = "Sem resposta do servidor central."; i.Fazer = "Pode instalar assim mesmo e ativar depois, em Sistema, Licença (F4)."; return Estado.Aviso;
            }));
            l.Add(new Item("Chave de ativação", i =>
            {
                var k = Regex.Replace(E.Chave ?? "", "[^A-Za-z0-9]", ""); if (k == "") { i.Detalhe = "Sem chave agora."; i.Fazer = JaInstalado ? "" : "O programa abre, mas só vende depois de ativar em Sistema, Licença (F4)."; return JaInstalado ? Estado.Ok : Estado.Aviso; }
                if (!_central) { i.Detalhe = "Não foi possível conferir a chave sem internet."; i.Fazer = "Ative depois, dentro do programa."; return Estado.Aviso; }
                int s; Dictionary<string, object> r; try { r = Rede.Pedir(E.Central.TrimEnd('/') + "/api/loja/conferir-chave", "POST", new { cnpj = E.Cnpj, chave = E.Chave }, null, null, out s, 15000); } catch (WebException) { i.Detalhe = "A internet caiu durante a conferência."; i.Fazer = "Verifique de novo."; return Estado.Aviso; }
                if (s == 429) throw new Problema("Muitas tentativas seguidas.", "Espere um minuto e verifique de novo.");
                if (s != 200) throw new Problema(r.Texto("erro") == "" ? "O servidor central não aceitou a chave." : r.Texto("erro"), "Copie a chave do painel, na página da loja, ou peça outra ao suporte.");
                i.Detalhe = r.Texto("loja"); return Estado.Ok;
            }));
        }
        private bool _central;

        private void Caixa(List<Item> l)
        {
            l.Add(new Item("Servidor da loja encontrado", i =>
            {
                var cod = Rede.NormalizarCodigo(E.CodigoCaixa); if (cod == "") throw new Problema("O código do servidor não está completo.", "São 16 letras e números. Ele aparece no servidor ao terminar a instalação e fica no arquivo Codigo dos caixas.txt.");
                _host = Rede.Procurar(cod, E.EnderecoServidor, E.PortaRede, out _cert); if (_host == null) throw new Problema("O servidor da loja não foi encontrado na rede.", "Confira se o servidor está ligado, se os dois computadores estão na mesma rede e se o código foi digitado certo.");
                var mudou = !string.IsNullOrWhiteSpace(E.EnderecoServidor) && !E.EnderecoServidor.Trim().Equals(_host, StringComparison.OrdinalIgnoreCase); i.Detalhe = (mudou ? "Não estava no endereço informado. " : "") + "Encontrado: " + _host; return mudou ? Estado.Resolvido : Estado.Ok;
            }));
            l.Add(new Item("Conexão com os dados", i =>
            {
                if (_cert == null) throw new Problema("Depende do servidor da loja.", "Corrija o item acima primeiro.");
                int s; var r = Rede.Pedir(Url("/saude"), "GET", null, null, _cert, out s); if (s != 200 || r.Texto("banco") != "ok") throw new Problema("O servidor respondeu, mas o banco de dados dele está parado.", "Reinicie o computador servidor e verifique de novo.");
                _versaoServidor = r.Texto("versao"); return Estado.Ok;
            }));
            l.Add(new Item("Mesma versão do servidor", i =>
            {
                if (_cert == null) throw new Problema("Depende do servidor da loja.", "Corrija o item do servidor primeiro.");
                if (_versaoServidor == P.Manifesto.Texto("servidor")) return Estado.Ok; throw new Problema("O servidor está na versão " + _versaoServidor + " e este instalador é da " + P.Manifesto.Texto("servidor") + ".", "Use no caixa o mesmo instalador do servidor. Se este for mais novo, atualize o servidor primeiro.");
            }));
            l.Add(new Item("Usuário e chave de ativação", i =>
            {
                if ((E.Chave ?? "").Trim() == "") { i.Detalhe = "Sem chave agora."; i.Fazer = "O programa abre, mas só vende depois de ativar em Sistema, Licença (F4)."; return Estado.Aviso; }
                if (_cert == null) throw new Problema("Depende do servidor da loja.", "Corrija o item do servidor primeiro.");
                Entrar(); return Estado.Ok;
            }));
            l.Add(new Item("Impressora do caixa", i =>
            {
                var padrao = ""; try { padrao = new System.Drawing.Printing.PrinterSettings().PrinterName; } catch (Exception) { }
                if (string.IsNullOrEmpty(padrao) || padrao.IndexOf("PDF", StringComparison.OrdinalIgnoreCase) >= 0 || padrao.IndexOf("OneNote", StringComparison.OrdinalIgnoreCase) >= 0 || padrao.IndexOf("XPS", StringComparison.OrdinalIgnoreCase) >= 0 || padrao.IndexOf("Fax", StringComparison.OrdinalIgnoreCase) >= 0) { i.Detalhe = "A impressora padrão não é a do caixa."; i.Fazer = "Ligue a impressora e marque como padrão nas configurações do Windows. Pode fazer depois."; return Estado.Aviso; }
                i.Detalhe = padrao; return Estado.Ok;
            }));
        }
        private string _versaoServidor = "", _token;
        private string Url(string p) { return "https://" + _host + ":" + E.PortaRede + "/api" + p; }
        private void Entrar()
        {
            int s; var r = Rede.Pedir(Url("/sessao"), "POST", new { usuario = E.Usuario, senha = E.Senha, terminal = Environment.MachineName, maquina = Maquina.Impressao() }, null, _cert, out s);
            if (s == 429) throw new Problema(r.Texto("erro"), "Espere e verifique de novo."); if (s != 200) throw new Problema("O servidor não aceitou o usuário ou a senha.", "Volte e digite o usuário e a senha que entram no programa.");
            _token = r.Texto("token"); _segredos.Add(_token);
        }

        public static bool CnpjCerto(string d)
        {
            if (d.Length != 14 || d.Distinct().Count() == 1) return false;
            int Dv(int n) { int s = 0, p = 2; for (var i = n - 1; i >= 0; i--) { s += (d[i] - '0') * p; p = p == 9 ? 2 : p + 1; } var r = s % 11; return r < 2 ? 0 : 11 - r; }
            return Dv(12) == d[12] - '0' && Dv(13) == d[13] - '0';
        }

        /// <summary>Roda um item e transforma qualquer falha em texto para a pessoa.</summary>
        public bool Rodar(Item i)
        {
            i.Estado = Estado.Fazendo; i.Detalhe = i.Fazer = ""; i.Andamento = 0; Mudou();
            try { i.Estado = i.Conferir(i); }
            catch (Problema p) { i.Estado = Estado.Erro; i.Detalhe = p.Message; i.Fazer = p.Fazer; }
            catch (Exception x) { i.Estado = Estado.Erro; i.Detalhe = "Algo inesperado aconteceu."; i.Fazer = "Tente de novo. Se repetir, envie o relatório ao suporte."; R.Linha(x.ToString()); }
            R.Linha(i.Nome + ": " + i.Estado + (i.Detalhe == "" ? "" : " (" + i.Detalhe + ")")); Mudou(); return i.Estado != Estado.Erro;
        }
    }
}
