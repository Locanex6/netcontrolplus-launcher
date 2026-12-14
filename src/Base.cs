// Instalador do NetControlPlus. Roda no .NET Framework que ja vem no Windows 10/11: nao precisa instalar nada antes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Instalador
{
    public enum Estado { Espera, Fazendo, Ok, Resolvido, Aviso, Erro }

    /// <summary>Problema explicado para quem esta instalando: o que houve e o que fazer.</summary>
    public class Problema : Exception
    {
        public string Fazer;
        public Problema(string oQue, string fazer = "") : base(oQue) { Fazer = fazer; }
    }

    public class Escolhas
    {
        public bool Servidor = true, Atalho = true, Teste;
        public string Pasta = @"C:\NetControlPlus", Copias = @"C:\NetControlPlus\Copias";
        public string Cnpj = "", Nome = "", Uf = "", Usuario = "", Senha = "", Chave = "", CodigoCaixa = "", EnderecoServidor = "", Central = "";
        public int PortaBanco = 5432, PortaRede = 5443, PortaLocal = 5088;
        public string ArquivoChavesTeste = "";   // so nos testes do laboratorio
        public string FalharEm = "";             // so nos testes: provoca erro numa etapa para conferir a volta atras
    }

    public static class Json
    {
        public static string Escrever(object o) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o); }
        public static Dictionary<string, object> Ler(string s) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(s); }
        public static T Ler<T>(string s) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(s); }
        public static string Texto(this Dictionary<string, object> d, string k) { return d != null && d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v) : ""; }
        public static bool Sim(this Dictionary<string, object> d, string k) { return d != null && d.TryGetValue(k, out var v) && v is bool b && b; }
    }

    /// <summary>Relatorio da instalacao. Os segredos digitados sao trocados por asteriscos antes de gravar qualquer linha.</summary>
    public class Relatorio
    {
        private readonly StringBuilder _s = new StringBuilder();
        private readonly Func<IEnumerable<string>> _segredos;
        public Relatorio(Func<IEnumerable<string>> segredos) { _segredos = segredos; Linha("NetControlPlus, relatório da instalação"); }
        public void Linha(string t)
        {
            foreach (var x in _segredos()) if (!string.IsNullOrEmpty(x) && x.Length >= 4) t = t.Replace(x, "****");
            lock (_s) _s.AppendLine(DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss  ") + t.Replace("\r", "").Replace("\n", " | "));
        }
        public string Texto { get { lock (_s) return _s.ToString(); } }
        public void Gravar(string arquivo) { try { Directory.CreateDirectory(Path.GetDirectoryName(arquivo)); File.WriteAllText(arquivo, Texto, new UTF8Encoding(true)); } catch (Exception) { } }
    }

    public static class Maquina
    {
        // mesma conta do programa (frontend/electron/maquina.ts): so o hash sai daqui
        public static string[] Impressao()
        {
            string Reg(string chave, string valor) { using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) using (var k = b.OpenSubKey(chave)) return (Convert.ToString(k == null ? "" : k.GetValue(valor)) ?? "").Trim(); }
            const string bios = @"HARDWARE\DESCRIPTION\System\BIOS";
            var placa = string.Join("|", new[] { "SystemManufacturer", "SystemProductName", "BaseBoardManufacturer", "BaseBoardProduct" }.Select(v => Reg(bios, v)));
            var disco = "";
            if (GetVolumeInformation((Environment.GetEnvironmentVariable("SystemDrive") ?? "C:") + "\\", null, 0, out var serie, out _, out _, null, 0)) disco = (serie >> 16).ToString("X4") + "-" + (serie & 0xFFFF).ToString("X4");
            return new[] { Reg(@"SOFTWARE\Microsoft\Cryptography", "MachineGuid"), placa.Replace("|", "") == "" ? "" : placa, disco }.Select(Hash).ToArray();
        }
        private static string Hash(string item)
        {
            if (item.Trim() == "") return "";
            using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes("NetControlPlus-maquina|" + item.Trim().ToUpperInvariant())).Select(b => b.ToString("x2")));
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeInformation(string raiz, StringBuilder nome, int tn, out uint serie, out uint max, out uint sinal, StringBuilder fs, int tf);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct HORA { public ushort Ano, Mes, DiaSemana, Dia, Hora, Min, Seg, Ms; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetSystemTime(ref HORA h);
        public static bool AcertarHora(DateTime utc)
        {
            var h = new HORA { Ano = (ushort)utc.Year, Mes = (ushort)utc.Month, Dia = (ushort)utc.Day, Hora = (ushort)utc.Hour, Min = (ushort)utc.Minute, Seg = (ushort)utc.Second, Ms = (ushort)utc.Millisecond };
            return SetSystemTime(ref h);
        }
        /// <summary>Hora certa pela internet (NTP do NIC.br, com o do Windows de reserva). Null = sem resposta.</summary>
        public static TimeSpan? Atraso()
        {
            foreach (var s in new[] { "a.ntp.br", "b.ntp.br", "time.windows.com" })
                try
                {
                    using (var u = new UdpClient())
                    {
                        u.Client.ReceiveTimeout = 2500; u.Connect(s, 123);
                        var p = new byte[48]; p[0] = 0x1B; u.Send(p, 48);
                        IPEndPoint q = null; var r = u.Receive(ref q); if (r.Length < 48) continue;
                        ulong seg = (ulong)r[40] << 24 | (ulong)r[41] << 16 | (ulong)r[42] << 8 | r[43], fr = (ulong)r[44] << 24 | (ulong)r[45] << 16 | (ulong)r[46] << 8 | r[47];
                        if (seg == 0) continue;
                        return new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seg).AddMilliseconds(fr * 1000 / 4294967296UL) - DateTime.UtcNow;
                    }
                }
                catch (SocketException) { }
            return null;
        }
        public static bool PortaLivre(int porta)
        {
            if (System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == porta)) return false;
            try { var l = new TcpListener(IPAddress.Loopback, porta); l.Start(); l.Stop(); return true; } catch (SocketException) { return false; }
        }
        public static string Executar(string exe, string args, out int codigo, string entrada = null, string pasta = null, Dictionary<string, string> amb = null, int limite = 600000)
        {
            var i = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = pasta ?? Path.GetDirectoryName(exe) ?? "" };
            // nada do ambiente da maquina (senhas, modos de teste) passa para os nossos programas
            foreach (var k in i.EnvironmentVariables.Keys.Cast<string>().Where(k => k.StartsWith("PG", StringComparison.OrdinalIgnoreCase) || k.StartsWith("NCP_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("DOTNET", StringComparison.OrdinalIgnoreCase) || k.StartsWith("ASPNETCORE", StringComparison.OrdinalIgnoreCase)).ToList()) i.EnvironmentVariables.Remove(k);
            if (amb != null) foreach (var kv in amb) i.EnvironmentVariables[kv.Key] = kv.Value;
            using (var p = Process.Start(i))
            {
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (entrada != null) { var b = new UTF8Encoding(false).GetBytes(entrada); p.StandardInput.BaseStream.Write(b, 0, b.Length); }
                p.StandardInput.Close();
                if (!p.WaitForExit(limite)) { try { p.Kill(); } catch (InvalidOperationException) { } throw new Problema("Um programa do instalador parou de responder.", "Tente de novo. Se repetir, envie o relatório ao suporte."); }
                codigo = p.ExitCode;
                // um filho que fica rodando (banco de dados) segura a saida aberta: nao esperar por ele
                Task.WaitAll(new Task[] { o, e }, 3000);
                return (o.IsCompleted ? o.Result : "") + (e.IsCompleted ? e.Result : "");
            }
        }
    }

    /// <summary>Conversa com o servidor da loja aceitando um unico certificado (o do codigo digitado no caixa).</summary>
    public static class Rede
    {
        private const string Letras = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        public static string Codigo(byte[] der)
        {
            byte[] h; using (var s = SHA256.Create()) h = s.ComputeHash(der);
            var t = new StringBuilder();
            for (var i = 0; i < 16; i++) { var b = i * 5; var v = ((h[b / 8] << 8 | h[b / 8 + 1]) >> (11 - b % 8)) & 31; if (i > 0 && i % 4 == 0) t.Append('-'); t.Append(Letras[v]); }
            return t.ToString();
        }
        public static string NormalizarCodigo(string s) { var x = new string((s ?? "").ToUpperInvariant().Where(c => Letras.IndexOf(c) >= 0).ToArray()); return x.Length == 16 ? string.Join("-", Enumerable.Range(0, 4).Select(i => x.Substring(i * 4, 4))) : ""; }

        public static byte[] CertificadoDe(string host, int porta, int limite)
        {
            try
            {
                using (var t = new TcpClient())
                {
                    if (!t.ConnectAsync(host, porta).Wait(limite)) return null;
                    byte[] der = null;
                    using (var s = new SslStream(t.GetStream(), false, (a, c, d, f) => { der = c == null ? null : c.GetRawCertData(); return true; }))
                    { if (!s.AuthenticateAsClientAsync("NetControlPlus", null, System.Security.Authentication.SslProtocols.Tls12, false).Wait(limite + 1500)) return null; }
                    return der;
                }
            }
            catch (Exception) { return null; }   // endereco sem servidor: e o normal durante a procura
        }
        /// <summary>Procura o servidor: o nome informado, depois todos os enderecos da rede local. So serve o que tiver o certificado do codigo.</summary>
        public static string Procurar(string codigo, string nome, int porta, out byte[] cert)
        {
            cert = null;
            if (!string.IsNullOrWhiteSpace(nome)) { var c = CertificadoDe(nome.Trim(), porta, 3000); if (c != null && Codigo(c) == codigo) { cert = c; return nome.Trim(); } }
            var alvos = new List<string>();
            foreach (var n in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && x.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback))
                foreach (var a in n.GetIPProperties().UnicastAddresses.Where(x => x.Address.AddressFamily == AddressFamily.InterNetwork))
                { var b = a.Address.GetAddressBytes(); if (b[0] == 169) continue; for (var i = 1; i < 255; i++) alvos.Add(b[0] + "." + b[1] + "." + b[2] + "." + i); }
            string achou = null; byte[] dele = null; var trava = new object();
            Parallel.ForEach(alvos.Distinct(), new ParallelOptions { MaxDegreeOfParallelism = 64 }, (ip, estado) =>
            {
                var c = CertificadoDe(ip, porta, 900);
                if (c != null && Codigo(c) == codigo) lock (trava) { achou = ip; dele = c; estado.Stop(); }
            });
            cert = dele;
            if (achou == null) return null;
            try { var h = Dns.GetHostEntry(achou).HostName; var c2 = CertificadoDe(h, porta, 2000); if (c2 != null && Codigo(c2) == codigo && System.Text.RegularExpressions.Regex.IsMatch(h, "^[A-Za-z0-9.-]+$")) return h; } catch (SocketException) { }
            return achou;
        }
        public static Dictionary<string, object> Pedir(string url, string metodo, object corpo, string token, byte[] cert, out int status, int limite = 30000)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            var r = (HttpWebRequest)WebRequest.Create(url); r.Method = metodo; r.Timeout = limite; r.ReadWriteTimeout = limite; r.Accept = "application/json"; r.Proxy = cert != null || url.StartsWith("http://127.") ? null : r.Proxy;
            if (cert != null) { r.Host = "localhost"; r.ServerCertificateValidationCallback = (a, c, d, f) => c != null && c.GetRawCertData().SequenceEqual(cert); }
            if (token != null) r.Headers["Authorization"] = "Bearer " + token;
            if (corpo != null) { r.ContentType = "application/json"; var b = Encoding.UTF8.GetBytes(Json.Escrever(corpo)); r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)r.GetResponse(); }
            catch (WebException e) when (e.Response is HttpWebResponse) { resp = (HttpWebResponse)e.Response; }
            using (resp) using (var l = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) { status = (int)resp.StatusCode; var t = l.ReadToEnd(); try { return Json.Ler(t) ?? new Dictionary<string, object>(); } catch (Exception) { return new Dictionary<string, object>(); } }
        }
        public static string Pem(byte[] der) { return "-----BEGIN CERTIFICATE-----\n" + Convert.ToBase64String(der, Base64FormattingOptions.InsertLineBreaks).Replace("\r", "") + "\n-----END CERTIFICATE-----\n"; }
    }
}
