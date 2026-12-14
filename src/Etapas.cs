using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Instalador
{
    public partial class Motor
    {
        public const string SvcBanco = "NetControlPlusDados", SvcLoja = "NetControlPlusLoja", Regra = "NetControlPlus (caixas da loja)";
        public string CodigoDosCaixas = "", AvisoFinal = "";
        private string[] PastasPrograma { get { return E.Servidor ? new[] { "programa", "servidor", "banco", "regras-nfe" } : new[] { "programa" }; } }
        private bool _dadosNovos, _cfgNova; private Process _console; private string _senhaAdmin;

        public List<Item> Etapas()
        {
            var l = new List<Item> { new Item("Copiar o programa", Copiar, DesfazerCopia) };
            if (E.Servidor)
            {
                l.Add(new Item("Banco de dados da loja", Banco, DesfazerBanco));
                l.Add(new Item("Usuário próprio do banco", i => { var r = Etapa("banco", new { senhaAdmin = _senhaAdmin }); CodigoDosCaixas = r.Texto("codigoCaixa"); return Estado.Ok; }, () => { if (_cfgNova) Apagar(Em("config", "loja.json")); }));
                l.Add(new Item("Tabelas", i => { var r = Etapa("tabelas", new { migracoes = Em("servidor", "tabelas"), @base = Em("servidor", "base_inicial.sql") }); i.Detalhe = r.Texto("aplicadas") == "0" ? "Já estavam em dia." : r.Texto("aplicadas") + " de " + r.Texto("total") + " aplicadas."; return Estado.Ok; }));
                l.Add(new Item("Dados da loja e primeiro usuário", i => { var r = Etapa("loja", new { cnpj = E.Cnpj, nome = E.Nome, uf = E.Uf, usuario = E.Usuario, senha = E.Senha }); if (r.Sim("mantida")) i.Detalhe = "A loja já existia. Usuários, senhas e dados foram mantidos."; return Estado.Ok; }));
                l.Add(new Item("Gravar e ler um registro de teste", i => { var r = Etapa("conferir", new { }); i.Detalhe = r.Texto("tabelas") + " tabelas conferidas."; return Estado.Ok; }));
                l.Add(new Item("Regras oficiais da nota fiscal", i => { var n = Directory.GetFiles(Em("regras-nfe"), "*.xsd", SearchOption.AllDirectories).Length; if (n < 20) throw new Problema("Faltam os arquivos oficiais da nota fiscal.", "Baixe o instalador de novo."); return Estado.Ok; }));
                l.Add(new Item("Cópia de segurança de teste", i => { var r = Etapa("copia", new { }); i.Detalhe = "Feita e lida de volta em " + E.Copias + "."; return Estado.Ok; }));
                l.Add(new Item("Proteger as pastas", i => { Proteger(); return Estado.Ok; }));
                l.Add(new Item("Servidor da loja no ar", ServidorNoAr, DesfazerServidor));
                l.Add(new Item("Ativação", AtivarServidor));
            }
            else
            {
                l.Add(new Item("Ligar ao servidor da loja", i =>
                {
                    Directory.CreateDirectory(Em("config")); var a = Em("config", "caixa.json"); if (File.Exists(a)) File.Copy(a, a + ".antes", true);
                    File.WriteAllText(a, Json.Escrever(new { endereco = _host, porta = E.PortaRede, certificado = Rede.Pem(_cert) }), new UTF8Encoding(false)); return Estado.Ok;
                }, () => { var a = Em("config", "caixa.json"); if (File.Exists(a + ".antes")) { File.Copy(a + ".antes", a, true); Apagar(a + ".antes"); } else Apagar(a); }));
                l.Add(new Item("Leitura dos dados do servidor", i =>
                {
                    if (_token == null) { int s0; if (Rede.Pedir(Url("/saude"), "GET", null, null, _cert, out s0).Texto("banco") != "ok") throw new Problema("O servidor da loja parou de responder.", "Verifique o servidor e tente de novo."); return Estado.Ok; }
                    int s; Rede.Pedir(Url("/sessao"), "GET", null, _token, _cert, out s); if (s != 200) throw new Problema("O servidor não deixou ler os dados.", "Tente de novo."); return Estado.Ok;
                }));
                l.Add(new Item("Proteger as pastas", i => { Proteger(); return Estado.Ok; }));
                l.Add(new Item("Ativação", i =>
                {
                    if (_token == null) return DeixarDepois(i); int s; var r = Rede.Pedir(Url("/licenca/ativar"), "POST", new { chave = E.Chave }, _token, _cert, out s, 60000);
                    if (s != 200) { i.Detalhe = r.Texto("erro") == "" ? "Não foi possível ativar agora." : r.Texto("erro"); i.Fazer = "Ative dentro do programa, em Sistema, Licença (F4)."; AvisoFinal = i.Fazer; return Estado.Aviso; }
                    i.Detalhe = "Este computador está ativado."; return Estado.Ok;
                }));
            }
            l.Add(new Item("Atalhos e remoção pelo Windows", Atalhos, DesfazerAtalhos));
            return l;
        }

        /// <summary>Executa tudo. Na primeira falha desfaz o que foi feito, de tras para a frente, e devolve o item que falhou.</summary>
        public Item Instalar(List<Item> etapas)
        {
            R.Linha("Instalação de " + (E.Servidor ? "servidor" : "caixa") + " em " + E.Pasta + (JaInstalado ? " (atualização)" : ""));
            var feitas = new Stack<Item>();
            foreach (var i in etapas)
            {
                feitas.Push(i); var ok = Rodar(i);
                if (ok && E.Teste && E.FalharEm == i.Nome) { i.Estado = Estado.Erro; i.Detalhe = "Falha provocada pelo teste."; ok = false; Mudou(); }
                if (ok) continue;
                R.Linha("Voltando atrás.");
                while (feitas.Count > 0) { var f = feitas.Pop(); if (f.Desfazer == null) continue; try { f.Desfazer(); R.Linha("desfeito: " + f.Nome); } catch (Exception x) { R.Linha("não foi possível desfazer " + f.Nome + ": " + x.Message); } }
                Registros(); return i;
            }
            foreach (var p in PastasPrograma) Remover(Em(p + ".antes")); Apagar(Em("config", "caixa.json.antes"));
            File.WriteAllText(Em("instalacao.json"), Json.Escrever(new { versao = P.Manifesto.Texto("versao"), tipo = E.Servidor ? "servidor" : "caixa", data = DateTime.Now.ToString("s") }));
            if (CodigoDosCaixas != "") File.WriteAllText(Em("config", "Codigo dos caixas.txt"), "Para instalar outro computador da loja, escolha \"Caixa ou balcão\" no instalador e digite:\r\n\r\n    Código do servidor: " + CodigoDosCaixas + "\r\n    Nome do servidor:   " + Environment.MachineName + "\r\n", new UTF8Encoding(true));
            Registros(); return null;
        }
        private void Registros() { R.Gravar(Path.Combine(Directory.Exists(E.Pasta) ? Em("registros") : Path.GetTempPath(), "instalacao-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt")); }

        // ---- programa
        private Estado Copiar(Item i)
        {
            Directory.CreateDirectory(Em("config")); Directory.CreateDirectory(Em("registros"));
            if (!E.Teste) { Parar(SvcLoja); Parar(SvcBanco); }
            var novo = Em(".novo"); Remover(novo);
            P.Extrair(novo, PastasPrograma, n => { i.Andamento = n; Mudou(); });
            foreach (var p in PastasPrograma)
            {
                Remover(Em(p + ".antes")); if (Directory.Exists(Em(p))) Mover(Em(p), Em(p + ".antes"));
                Mover(Path.Combine(novo, p), Em(p));
            }
            Remover(novo); return Estado.Ok;
        }
        private void DesfazerCopia()
        {
            Remover(Em(".novo"));
            foreach (var p in PastasPrograma) { if (Directory.Exists(Em(p + ".antes"))) { Remover(Em(p)); Mover(Em(p + ".antes"), Em(p)); } else if (!JaInstalado) Remover(Em(p)); }
            if (JaInstalado) { if (!E.Teste) { Iniciar(SvcBanco); Iniciar(SvcLoja); } return; }
            if (Directory.Exists(Em("config")) && !Directory.EnumerateFileSystemEntries(Em("config")).Any()) Directory.Delete(Em("config"));
        }
        private static void Mover(string de, string para)
        {
            for (var n = 0; ; n++) try { Directory.Move(de, para); return; }
                catch (IOException) when (n < 20) { Thread.Sleep(500); }   // o antivirus costuma segurar o arquivo novo por alguns segundos
                catch (UnauthorizedAccessException) when (n < 20) { Thread.Sleep(500); }
        }
        private static void Remover(string p) { for (var n = 0; Directory.Exists(p); n++) try { foreach (var f in Directory.GetFiles(p, "*", SearchOption.AllDirectories)) if ((File.GetAttributes(f) & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(p, true); } catch (Exception x) when ((x is IOException || x is UnauthorizedAccessException) && n < 20) { Thread.Sleep(500); } }
        private static void Apagar(string f) { if (File.Exists(f)) File.Delete(f); }

        // ---- banco de dados
        private string Bin(string n) { return Em("banco", "bin", n + ".exe"); }
        private static readonly byte[] Entropia = Encoding.ASCII.GetBytes("NetControlPlus.administrador");
        private Estado Banco(Item i)
        {
            var dados = Em("dados"); var cofre = Em("config", "administrador.dat"); _cfgNova = !File.Exists(Em("config", "loja.json"));
            if (File.Exists(Path.Combine(dados, "PG_VERSION")))
            {
                if (!File.Exists(cofre)) throw new Problema("Os dados da loja existem, mas falta a chave de administração deles.", "Não apague nada. Envie o relatório ao suporte.");
                _senhaAdmin = Encoding.ASCII.GetString(ProtectedData.Unprotect(File.ReadAllBytes(cofre), Entropia, DataProtectionScope.LocalMachine)); _segredos.Add(_senhaAdmin); i.Detalhe = "Os dados que já existiam foram mantidos.";
            }
            else
            {
                if (Directory.Exists(dados) && Directory.EnumerateFileSystemEntries(dados).Any()) throw new Problema("A pasta dos dados tem arquivos desconhecidos.", "Envie o relatório ao suporte. Nada foi apagado.");
                var b = new byte[24]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); _senhaAdmin = string.Concat(b.Select(x => x.ToString("x2"))); _segredos.Add(_senhaAdmin);
                _dadosNovos = true; Directory.CreateDirectory(dados); SoPara(dados, WindowsIdentity.GetCurrent().User);
                var s = Em("config", "s.tmp"); int c; string saida;
                try { File.WriteAllText(s, _senhaAdmin); saida = Maquina.Executar(Bin("initdb"), "-D \"" + dados + "\" -U postgres --pwfile=\"" + s + "\" -A scram-sha-256 -E UTF8 --locale=Portuguese_Brazil.1252 -k", out c); } finally { Apagar(s); }
                if (c != 0) { R.Linha(saida); throw new Problema("O banco de dados não pôde ser criado.", "Um antivírus pode ter bloqueado. Tente de novo; se repetir, envie o relatório ao suporte."); }
                File.WriteAllBytes(cofre, ProtectedData.Protect(Encoding.ASCII.GetBytes(_senhaAdmin), Entropia, DataProtectionScope.LocalMachine));
            }
            // so este computador fala com o banco; os caixas falam com o servidor da loja
            File.WriteAllText(Path.Combine(dados, "netcontrolplus.conf"), "listen_addresses = '127.0.0.1'\nport = " + E.PortaBanco + "\npassword_encryption = 'scram-sha-256'\nlog_destination = 'stderr'\nlogging_collector = on\nlog_filename = 'banco-%a.log'\nlog_truncate_on_rotation = on\nlog_rotation_age = 1d\nlog_min_messages = warning\n");
            var conf = Path.Combine(dados, "postgresql.conf"); if (!File.ReadAllText(conf).Contains("netcontrolplus.conf")) File.AppendAllText(conf, "\ninclude_if_exists = 'netcontrolplus.conf'\n");
            if (E.Teste) { int c; Maquina.Executar(Bin("pg_ctl"), "-D \"" + dados + "\" -l \"" + Em("registros", "banco.log") + "\" -w -t 60 start", out c); if (c != 0) throw new Problema("O banco de dados não subiu."); return Estado.Ok; }
            if (!Existe(SvcBanco))
            {
                Sc("create " + SvcBanco + " binPath= \"\\\"" + Bin("pg_ctl") + "\\\" runservice -N " + SvcBanco + " -D \\\"" + dados + "\\\" -w\" start= auto obj= \"NT SERVICE\\" + SvcBanco + "\" DisplayName= \"NetControlPlus (dados da loja)\"");
                Sc("failure " + SvcBanco + " reset= 86400 actions= restart/5000/restart/15000/restart/60000");
            }
            SoPara(dados, WindowsIdentity.GetCurrent().User, Conta(SvcBanco)); Iniciar(SvcBanco);
            for (var n = 0; ; n++) { int c; Maquina.Executar(Bin("pg_isready"), "-h 127.0.0.1 -p " + E.PortaBanco, out c); if (c == 0) break; if (n > 60) throw new Problema("O banco de dados não subiu.", "Reinicie o computador e tente de novo. Se repetir, envie o relatório ao suporte."); Thread.Sleep(500); }
            return Estado.Ok;
        }
        private void DesfazerBanco()
        {
            if (E.Teste) { int c; if (File.Exists(Bin("pg_ctl"))) Maquina.Executar(Bin("pg_ctl"), "-D \"" + Em("dados") + "\" -m fast -w stop", out c); } else Parar(SvcBanco);
            if (!_dadosNovos) return;   // dados que ja existiam nunca sao apagados
            if (!E.Teste && Existe(SvcBanco)) Sc("delete " + SvcBanco);
            Remover(Em("dados")); Apagar(Em("config", "administrador.dat"));
        }
        private Dictionary<string, object> Etapa(string nome, object extra)
        {
            var d = new Dictionary<string, object> { { "config", Em("config", "loja.json") }, { "pasta", E.Pasta }, { "portaBanco", E.PortaBanco }, { "portaRede", E.PortaRede }, { "pastaCopias", E.Copias }, { "central", E.Central == "" ? null : E.Central } };
            foreach (var p in extra.GetType().GetProperties()) d[p.Name] = p.GetValue(extra, null);
            var amb = E.ArquivoChavesTeste == "" ? null : new Dictionary<string, string> { { "ASPNETCORE_ENVIRONMENT", "Development" } };
            int c; var s = Maquina.Executar(Em("servidor", "dotnet", "dotnet.exe"), "\"" + Em("servidor", "NetControlPlus.Api.dll") + "\" instalar " + nome + (E.ArquivoChavesTeste == "" ? "" : " \"--Licenca:ArquivoCentral=" + E.ArquivoChavesTeste + "\""), out c, Json.Escrever(d), Em("servidor"), amb);
            var linha = s.Split('\n').Select(x => x.Trim()).LastOrDefault(x => x.StartsWith("{")); var r = linha == null ? null : Json.Ler(linha);
            if (r == null) { R.Linha(s); throw new Problema("O servidor da loja não respondeu ao instalador.", "Um antivírus pode ter bloqueado o programa. Tente de novo."); }
            if (!r.Sim("ok")) throw new Problema(r.Texto("erro"), nome == "loja" ? "Volte e corrija os dados da loja." : "Tente de novo. Se repetir, envie o relatório ao suporte.");
            return r;
        }

        // ---- servico da loja
        private Estado ServidorNoAr(Item i)
        {
            if (E.Teste)
            {
                var inf = new ProcessStartInfo(Em("servidor", "NetControlPlus.Servico.exe"), "/console --PortaLocal=" + E.PortaLocal + " --Backup:Automatico=false" + (E.ArquivoChavesTeste == "" ? "" : " \"--Licenca:ArquivoCentral=" + E.ArquivoChavesTeste + "\"")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
                if (E.ArquivoChavesTeste != "") inf.EnvironmentVariables["ASPNETCORE_ENVIRONMENT"] = "Development"; _console = Process.Start(inf);
            }
            else
            {
                if (!Existe(SvcLoja))
                {
                    Sc("create " + SvcLoja + " binPath= \"\\\"" + Em("servidor", "NetControlPlus.Servico.exe") + "\\\"\" start= auto depend= " + SvcBanco + " obj= \"NT SERVICE\\" + SvcLoja + "\" DisplayName= \"NetControlPlus (servidor da loja)\"");
                    Sc("failure " + SvcLoja + " reset= 86400 actions= restart/5000/restart/15000/restart/60000");
                }
                Proteger(); Iniciar(SvcLoja);
                int c; Netsh("advfirewall firewall delete rule name=\"" + Regra + "\"", false);
                Netsh("advfirewall firewall add rule name=\"" + Regra + "\" dir=in action=allow protocol=TCP localport=" + E.PortaRede + " remoteip=localsubnet profile=private,domain program=\"" + Em("servidor", "dotnet", "dotnet.exe") + "\"", true); c = 0;
            }
            for (var n = 0; n < 120; n++) { try { int s; if (Rede.Pedir("http://127.0.0.1:" + E.PortaLocal + "/api/saude", "GET", null, null, null, out s, 3000).Texto("banco") == "ok") { var cert = Rede.CertificadoDe("127.0.0.1", E.PortaRede, 3000); if (cert != null && Rede.Codigo(cert) == CodigoDosCaixas) return Estado.Ok; } } catch (WebException) { } Thread.Sleep(500); }
            throw new Problema("O servidor da loja não respondeu.", "Outro programa pode estar usando a mesma porta. Reinicie o computador e tente de novo.");
        }
        public void PararTeste() { if (_console != null && !_console.HasExited) { try { _console.StandardInput.Close(); } catch (IOException) { } if (!_console.WaitForExit(10000)) _console.Kill(); } _console = null; }
        /// <summary>No teste nao ha servico: o servidor e o banco sao processos comuns, encerrados aqui.</summary>
        public void EncerrarTeste() { PararTeste(); int c; if (E.Servidor && File.Exists(Em("dados", "postmaster.pid"))) Maquina.Executar(Bin("pg_ctl"), "-D \"" + Em("dados") + "\" -m fast -w stop", out c); }
        private void DesfazerServidor() { if (E.Teste) { PararTeste(); return; } Parar(SvcLoja); if (JaInstalado) return; if (Existe(SvcLoja)) Sc("delete " + SvcLoja); Netsh("advfirewall firewall delete rule name=\"" + Regra + "\"", false); }

        private Estado DeixarDepois(Item i) { i.Detalhe = "Deixada para depois."; i.Fazer = "No programa: Sistema, Licença, F4."; AvisoFinal = "Falta ativar este computador: abra o programa e use Sistema, Licença (F4)."; return Estado.Aviso; }
        private Estado AtivarServidor(Item i)
        {
            if ((E.Chave ?? "").Trim() == "" && JaInstalado) { i.Detalhe = "Continua com a licença que já tinha."; return Estado.Ok; }
            if ((E.Chave ?? "").Trim() == "" || !_central) return DeixarDepois(i);
            Etapa("ativar", new { chave = E.Chave, terminal = Environment.MachineName, maquina = Maquina.Impressao() }); i.Detalhe = "Este computador está ativado."; return Estado.Ok;
        }

        // ---- permissoes: programa so para leitura; dados, copias e segredos so para quem precisa
        private static SecurityIdentifier Conta(string svc) { return (SecurityIdentifier)new NTAccount("NT SERVICE", svc).Translate(typeof(SecurityIdentifier)); }
        private static readonly SecurityIdentifier Sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), Admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), Usuarios = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        private static DirectorySecurity Regras(IEnumerable<Tuple<SecurityIdentifier, FileSystemRights>> quem)
        {
            var s = new DirectorySecurity(); s.SetAccessRuleProtection(true, false);
            foreach (var q in quem) s.AddAccessRule(new FileSystemAccessRule(q.Item1, q.Item2, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            return s;
        }
        private static Tuple<SecurityIdentifier, FileSystemRights> D(SecurityIdentifier s, FileSystemRights r) { return Tuple.Create(s, r); }
        private static void SoPara(string pasta, params SecurityIdentifier[] mais) { Directory.CreateDirectory(pasta); Directory.SetAccessControl(pasta, Regras(new[] { D(Sistema, FileSystemRights.FullControl), D(Admins, FileSystemRights.FullControl) }.Concat(mais.Select(m => D(m, FileSystemRights.FullControl))))); }
        private void Proteger()
        {
            var eu = WindowsIdentity.GetCurrent().User; var baseR = new List<Tuple<SecurityIdentifier, FileSystemRights>> { D(Sistema, FileSystemRights.FullControl), D(Admins, FileSystemRights.FullControl) };
            if (E.Teste) baseR.Add(D(eu, FileSystemRights.FullControl));
            Directory.SetAccessControl(E.Pasta, Regras(baseR.Concat(new[] { D(Usuarios, FileSystemRights.ReadAndExecute) })));
            if (!E.Servidor) return;
            var loja = !E.Teste && Existe(SvcLoja) ? new[] { D(Conta(SvcLoja), FileSystemRights.Modify) } : new Tuple<SecurityIdentifier, FileSystemRights>[0];
            Directory.SetAccessControl(Em("registros"), Regras(baseR.Concat(loja))); Directory.CreateDirectory(E.Copias); Directory.SetAccessControl(E.Copias, Regras(baseR.Concat(loja)));
            Directory.SetAccessControl(Em("config"), Regras(baseR.Concat(loja.Select(x => D(x.Item1, FileSystemRights.Read)))));
            if (!E.Teste && Existe(SvcBanco)) SoPara(Em("dados"), Conta(SvcBanco));
        }

        // ---- Windows
        private void Sc(string a) { int c; var s = Maquina.Executar(Path.Combine(Environment.SystemDirectory, "sc.exe"), a, out c, limite: 60000); if (c != 0) { R.Linha("sc " + a.Split(' ')[0] + ": " + s); throw new Problema("O Windows não aceitou criar o serviço da loja.", "Reinicie o computador e tente de novo."); } }
        private void Netsh(string a, bool exige) { int c; var s = Maquina.Executar(Path.Combine(Environment.SystemDirectory, "netsh.exe"), a, out c, limite: 60000); if (c != 0 && exige) { R.Linha("firewall: " + s); AvisoFinal = "O firewall não foi liberado: os caixas podem não achar este servidor. Fale com o suporte."; } }
        private static bool Existe(string s) { return System.ServiceProcess.ServiceController.GetServices().Any(x => x.ServiceName == s); }
        private static void Parar(string s) { if (!Existe(s)) return; using (var c = new System.ServiceProcess.ServiceController(s)) { if (c.Status == System.ServiceProcess.ServiceControllerStatus.Stopped) return; if (c.CanStop) c.Stop(); c.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60)); } }
        private static void Iniciar(string s) { if (!Existe(s)) return; using (var c = new System.ServiceProcess.ServiceController(s)) { if (c.Status != System.ServiceProcess.ServiceControllerStatus.Running) c.Start(); try { c.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Running, TimeSpan.FromSeconds(60)); } catch (System.ServiceProcess.TimeoutException) { throw new Problema("O serviço da loja demorou demais para subir.", "Reinicie o computador e tente de novo."); } } }

        private const string ChaveRemover = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\NetControlPlus";
        private static string PastaMenu { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "NetControlPlus.lnk"); } }
        private static string PastaMesa { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "NetControlPlus.lnk"); } }
        private Estado Atalhos(Item i)
        {
            var exe = Em("programa", "NetControlPlus.exe"); if (!File.Exists(exe)) throw new Problema("O programa não foi encontrado depois de copiado.", "Um antivírus pode ter removido. Tente de novo.");
            if (E.Teste) return Estado.Ok;
            Atalho(PastaMenu, exe); if (E.Atalho) Atalho(PastaMesa, exe);
            var rem = Em("instalador", "NetControlPlus-Instalador.exe"); Directory.CreateDirectory(Em("instalador"));   // so o programa de remover, sem o pacote
            using (var o = new FileStream(Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) using (var d = File.Create(rem)) { var falta = o.Length - 16 - TamanhoDoPacote(o); o.Position = 0; var b = new byte[1 << 16]; int l; while (falta > 0 && (l = o.Read(b, 0, (int)Math.Min(b.Length, falta))) > 0) { d.Write(b, 0, l); falta -= l; } }
            using (var bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var k = bk.CreateSubKey(ChaveRemover))
            { k.SetValue("DisplayName", "NetControlPlus"); k.SetValue("DisplayVersion", P.Manifesto.Texto("versao")); k.SetValue("Publisher", "NetControlPlus"); k.SetValue("InstallLocation", E.Pasta); k.SetValue("DisplayIcon", exe); k.SetValue("UninstallString", "\"" + rem + "\" /desinstalar"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(P.Tamanho / 1024), RegistryValueKind.DWord); }
            return Estado.Ok;
        }
        private static long TamanhoDoPacote(FileStream f) { var b = new byte[8]; f.Position = f.Length - 16; f.Read(b, 0, 8); return BitConverter.ToInt64(b, 0); }
        private static void Atalho(string onde, string alvo)
        {
            var t = Type.GetTypeFromProgID("WScript.Shell"); dynamic s = Activator.CreateInstance(t); dynamic a = s.CreateShortcut(onde); a.TargetPath = alvo; a.WorkingDirectory = Path.GetDirectoryName(alvo); a.Description = "NetControlPlus"; a.Save(); Marshal.FinalReleaseComObject(a); Marshal.FinalReleaseComObject(s);
        }
        private void DesfazerAtalhos() { if (E.Teste || JaInstalado) return; Apagar(PastaMenu); Apagar(PastaMesa); using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) b.DeleteSubKeyTree(ChaveRemover, false); Remover(Em("instalador")); }

        /// <summary>Remove o programa e os servicos. Os dados da loja, as copias e a configuracao ficam.</summary>
        public static string Desinstalar(string pasta)
        {
            foreach (var s in new[] { SvcLoja, SvcBanco }) { Parar(s); if (Existe(s)) { int c; Maquina.Executar(Path.Combine(Environment.SystemDirectory, "sc.exe"), "delete " + s, out c); } }
            int c2; Maquina.Executar(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall delete rule name=\"" + Regra + "\"", out c2);
            foreach (var p in new[] { "programa", "servidor", "banco", "regras-nfe" }) Remover(Path.Combine(pasta, p));
            Apagar(PastaMenu); Apagar(PastaMesa); using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) b.DeleteSubKeyTree(ChaveRemover, false);
            return Directory.Exists(Path.Combine(pasta, "dados")) ? "O programa foi removido. Os dados da loja e as cópias de segurança ficaram em " + pasta + "." : "O programa foi removido.";
        }
    }
}
