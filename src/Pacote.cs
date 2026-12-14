using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Instalador
{
    /// <summary>O pacote vai no fim do proprio instalador: [exe][zip][tamanho do zip, 8 bytes][marca, 8 bytes].</summary>
    public class Pacote : IDisposable
    {
        private static readonly byte[] Marca = Encoding.ASCII.GetBytes("NCPPACOT");
        private readonly FileStream _f; private readonly ZipArchive _zip;
        public readonly Dictionary<string, object> Manifesto; public readonly Dictionary<string, string> Arquivos; public readonly long Tamanho;

        private Pacote(string exe)
        {
            _f = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
            var fim = new byte[16]; _f.Position = Math.Max(0, _f.Length - 16); Ler(_f, fim);
            var t = BitConverter.ToInt64(fim, 0);
            if (!fim.Skip(8).SequenceEqual(Marca) || t <= 0 || t > _f.Length - 16) { _f.Dispose(); throw new Problema("O arquivo do instalador está incompleto.", "Baixe o instalador de novo e abra outra vez."); }
            _zip = new ZipArchive(new Trecho(_f, _f.Length - 16 - t, t), ZipArchiveMode.Read, false, Encoding.UTF8);
            using (var l = new StreamReader(_zip.GetEntry("manifesto.json").Open(), Encoding.UTF8)) Manifesto = Json.Ler(l.ReadToEnd());
            Arquivos = ((Dictionary<string, object>)Manifesto["arquivos"]).ToDictionary(k => k.Key, k => (string)k.Value);
            Tamanho = _zip.Entries.Sum(e => e.Length);
        }
        public static Pacote Abrir(string exe) { try { return new Pacote(exe); } catch (InvalidDataException) { throw new Problema("O arquivo do instalador está estragado.", "Baixe o instalador de novo e abra outra vez."); } }
        private static void Ler(Stream s, byte[] b) { var n = 0; while (n < b.Length) { var l = s.Read(b, n, b.Length - n); if (l == 0) break; n += l; } }

        public string Conferir(Action<int> andamento)
        {
            var n = 0; var vistos = new HashSet<string>();
            foreach (var e in _zip.Entries)
            {
                var nome = e.FullName.Replace('\\', '/'); if (nome == "manifesto.json" || nome.EndsWith("/")) continue;
                using (var s = e.Open()) using (var h = SHA256.Create()) if (!Arquivos.TryGetValue(nome, out var certo) || Hex(h.ComputeHash(s)) != certo) return nome;
                vistos.Add(nome); if (++n % 40 == 0) andamento(n * 100 / Arquivos.Count);
            }
            return vistos.Count == Arquivos.Count ? null : "arquivo faltando";
        }
        private static string Hex(byte[] b) { return string.Concat(b.Select(x => x.ToString("x2"))); }

        /// <summary>Extrai so as pastas pedidas, conferindo cada arquivo ao gravar. Nome que tente sair da pasta e recusado.</summary>
        public void Extrair(string destino, string[] pastas, Action<int> andamento)
        {
            var raiz = Path.GetFullPath(destino).TrimEnd('\\') + "\\"; var lista = _zip.Entries.Where(e => pastas.Any(p => e.FullName.Replace('\\', '/').StartsWith(p + "/"))).ToList(); var n = 0; var buf = new byte[1 << 17];
            foreach (var e in lista)
            {
                var nome = e.FullName.Replace('\\', '/'); if (nome.EndsWith("/")) continue;
                var alvo = Path.GetFullPath(Path.Combine(raiz, nome)); if (!alvo.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) throw new Problema("O pacote tem um arquivo fora do lugar.", "Baixe o instalador do endereço oficial.");
                Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                using (var h = SHA256.Create()) using (var s = e.Open())
                {
                    using (var o = new FileStream(alvo, FileMode.Create, FileAccess.Write, FileShare.None)) { int l; while ((l = s.Read(buf, 0, buf.Length)) > 0) { h.TransformBlock(buf, 0, l, null, 0); o.Write(buf, 0, l); } }
                    h.TransformFinalBlock(buf, 0, 0);
                    if (!Arquivos.TryGetValue(nome, out var certo) || Hex(h.Hash) != certo) throw new Problema("Um arquivo chegou diferente ao disco: " + nome, "Pode ser defeito no disco ou um antivírus. Tente de novo.");
                }
                if (++n % 25 == 0) andamento(n * 100 / lista.Count);
            }
        }
        public void Dispose() { _zip.Dispose(); _f.Dispose(); }

        private class Trecho : Stream
        {
            private readonly Stream _b; private readonly long _ini, _tam; private long _pos;
            public Trecho(Stream b, long ini, long tam) { _b = b; _ini = ini; _tam = tam; }
            public override bool CanRead { get { return true; } } public override bool CanSeek { get { return true; } } public override bool CanWrite { get { return false; } }
            public override long Length { get { return _tam; } } public override long Position { get { return _pos; } set { _pos = value; } }
            public override int Read(byte[] b, int o, int n) { var m = (int)Math.Min(n, _tam - _pos); if (m <= 0) return 0; _b.Position = _ini + _pos; var l = _b.Read(b, o, m); _pos += l; return l; }
            public override long Seek(long o, SeekOrigin w) { _pos = w == SeekOrigin.Begin ? o : w == SeekOrigin.Current ? _pos + o : _tam + o; return _pos; }
            public override void Flush() { } public override void SetLength(long v) { throw new NotSupportedException(); } public override void Write(byte[] b, int o, int n) { throw new NotSupportedException(); }
        }
    }
}
