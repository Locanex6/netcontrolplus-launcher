// Servico do Windows "NetControlPlusLoja": mantem o servidor da loja no ar e guarda o registro de funcionamento.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;

public class Servico : ServiceBase
{
    private readonly string _raiz = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
    private readonly string _extra;
    private readonly ManualResetEvent _parar = new ManualResetEvent(false);
    private Thread _linha;
    private Process _filho;
    private readonly object _trava = new object();
    private IntPtr _grupo;

    private Servico(string extra) { ServiceName = "NetControlPlusLoja"; CanShutdown = true; _extra = extra; }

    public static void Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "/console")   // testes: o mesmo codigo, sem instalar servico
        {
            var s = new Servico(string.Join(" ", a.Skip(1).Select(x => "\"" + x + "\"")));
            s.OnStart(a); Console.In.ReadToEnd(); s.OnStop(); return;
        }
        Run(new Servico(""));
    }

    protected override void OnStart(string[] args)
    {
        _grupo = CreateJobObject(IntPtr.Zero, null);   // se este programa cair, o servidor cai junto e o Windows sobe os dois de novo
        var l = new LIMITE { Sinais = 0x2000 }; SetInformationJobObject(_grupo, 9, ref l, Marshal.SizeOf(typeof(LIMITE)));
        _linha = new Thread(Vigiar) { IsBackground = true }; _linha.Start();
    }
    protected override void OnStop() { _parar.Set(); Process p = _filho; try { if (p != null && !p.HasExited) p.Kill(); } catch (InvalidOperationException) { } if (_linha != null) _linha.Join(8000); }
    protected override void OnShutdown() { OnStop(); }

    private void Vigiar()
    {
        int[] esperas = { 2, 5, 15, 60 }; var quedas = 0;
        while (!_parar.WaitOne(0))
        {
            var inicio = DateTime.UtcNow;
            try
            {
                var i = new ProcessStartInfo(Path.Combine(_raiz, @"servidor\dotnet\dotnet.exe"), "\"" + Path.Combine(_raiz, @"servidor\NetControlPlus.Api.dll") + "\" --loja \"" + Path.Combine(_raiz, @"config\loja.json") + "\" " + _extra)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.Combine(_raiz, "servidor") };
                foreach (var k in i.EnvironmentVariables.Keys.Cast<string>().Where(k => k.StartsWith("NCP_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("DOTNET", StringComparison.OrdinalIgnoreCase)).ToList()) i.EnvironmentVariables.Remove(k);
                i.EnvironmentVariables["NCP_XSD_NFE"] = Path.Combine(_raiz, "regras-nfe"); i.EnvironmentVariables["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1"; i.EnvironmentVariables["DOTNET_MULTILEVEL_LOOKUP"] = "0";
                using (var p = new Process { StartInfo = i })
                {
                    p.OutputDataReceived += (o, e) => Registrar(e.Data); p.ErrorDataReceived += (o, e) => Registrar(e.Data);
                    p.Start(); AssignProcessToJobObject(_grupo, p.Handle); _filho = p; p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.WaitForExit();
                    if (!_parar.WaitOne(0)) Registrar("O servidor parou (codigo " + p.ExitCode + "). Subindo de novo.");
                }
            }
            catch (Exception x) { Registrar("Nao foi possivel subir o servidor: " + x.Message); }
            quedas = DateTime.UtcNow - inicio > TimeSpan.FromMinutes(5) ? 0 : quedas + 1;
            _parar.WaitOne(TimeSpan.FromSeconds(esperas[Math.Min(esperas.Length - 1, Math.Max(0, quedas - 1))]));
        }
    }

    private string _dia = "";
    private void Registrar(string linha)
    {
        if (linha == null) return;
        lock (_trava)
            try
            {
                var pasta = Path.Combine(_raiz, "registros"); var hoje = DateTime.Now.ToString("yyyy-MM-dd"); Directory.CreateDirectory(pasta);
                if (hoje != _dia) { _dia = hoje; foreach (var v in Directory.GetFiles(pasta, "servidor-*.log").Where(f => File.GetLastWriteTime(f) < DateTime.Now.AddDays(-15))) File.Delete(v); }
                var arq = Path.Combine(pasta, "servidor-" + hoje + ".log");
                if (!File.Exists(arq) || new FileInfo(arq).Length < 50L << 20) File.AppendAllText(arq, linha + Environment.NewLine, Encoding.UTF8);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LIMITE { public long T1, T2; public uint Sinais; public UIntPtr Min, Max; public uint Ativos; public UIntPtr Afin; public uint Prio, Agenda; public ulong a, b, c, d, e, f; public UIntPtr g, h, i, j; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr a, string n);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr h, int tipo, ref LIMITE l, int t);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr h, IntPtr p);
}
