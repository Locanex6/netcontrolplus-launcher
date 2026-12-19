// Troca o icone de um .exe (usado no NetControlPlus.exe do Electron ao montar o pacote). Uso: TrocarIcone.exe <arquivo.exe> <icone.ico>
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

static class TrocarIcone
{
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string f, IntPtr h, uint fl);
    [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr h);
    delegate bool Nomes(IntPtr m, IntPtr tipo, IntPtr nome, IntPtr p);
    delegate bool Linguas(IntPtr m, IntPtr tipo, IntPtr nome, ushort lang, IntPtr p);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool EnumResourceNames(IntPtr m, IntPtr tipo, Nomes f, IntPtr p);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool EnumResourceLanguages(IntPtr m, IntPtr tipo, IntPtr nome, Linguas f, IntPtr p);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr BeginUpdateResource(string f, bool apagar);
    [DllImport("kernel32", SetLastError = true)] static extern bool UpdateResource(IntPtr h, IntPtr tipo, IntPtr nome, ushort lang, byte[] d, uint t);
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool UpdateResource(IntPtr h, IntPtr tipo, string nome, ushort lang, byte[] d, uint t);
    [DllImport("kernel32", SetLastError = true)] static extern bool EndUpdateResource(IntPtr h, bool descartar);
    static readonly IntPtr RT_ICON = (IntPtr)3, RT_GROUP_ICON = (IntPtr)14;

    static int Main(string[] a)
    {
        var ico = File.ReadAllBytes(a[1]); int n = BitConverter.ToUInt16(ico, 4);
        // grupos e icones que ja existem (nome e lingua)
        var grupos = new List<Tuple<object, ushort>>(); var icones = new List<Tuple<int, ushort>>();
        var m = LoadLibraryEx(a[0], IntPtr.Zero, 0x2 | 0x20);
        if (m == IntPtr.Zero) { Console.Error.WriteLine("nao abriu " + a[0]); return 1; }
        EnumResourceNames(m, RT_GROUP_ICON, (h, t, nome, p) => { object k = ((long)nome >> 16) == 0 ? (object)(int)nome : Marshal.PtrToStringUni(nome); EnumResourceLanguages(h, t, nome, (h2, t2, n2, l, p2) => { grupos.Add(Tuple.Create(k, l)); return true; }, IntPtr.Zero); return true; }, IntPtr.Zero);
        EnumResourceNames(m, RT_ICON, (h, t, nome, p) => { if (((long)nome >> 16) == 0) { var id = (int)nome; EnumResourceLanguages(h, t, nome, (h2, t2, n2, l, p2) => { icones.Add(Tuple.Create(id, l)); return true; }, IntPtr.Zero); } return true; }, IntPtr.Zero);
        FreeLibrary(m);
        if (grupos.Count == 0) grupos.Add(Tuple.Create((object)1, (ushort)1033));
        var u = BeginUpdateResource(a[0], false); if (u == IntPtr.Zero) { Console.Error.WriteLine("nao gravou"); return 1; }
        foreach (var i in icones) UpdateResource(u, RT_ICON, (IntPtr)i.Item1, i.Item2, null, 0);
        var lang = grupos[0].Item2; var grupo = new MemoryStream(); var w = new BinaryWriter(grupo); w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)n);
        for (var i = 0; i < n; i++)
        {
            var e = 6 + 16 * i; int tam = BitConverter.ToInt32(ico, e + 8), off = BitConverter.ToInt32(ico, e + 12); var d = new byte[tam]; Array.Copy(ico, off, d, 0, tam);
            if (!UpdateResource(u, RT_ICON, (IntPtr)(i + 1), lang, d, (uint)tam)) { Console.Error.WriteLine("icone " + i + " falhou"); return 1; }
            w.Write(ico, e, 8); w.Write(tam); w.Write((ushort)(i + 1));
        }
        var g = grupo.ToArray();
        foreach (var gr in grupos) { if (gr.Item1 is int id) UpdateResource(u, RT_GROUP_ICON, (IntPtr)id, gr.Item2, null, 0); else UpdateResource(u, RT_GROUP_ICON, (string)gr.Item1, gr.Item2, null, 0); }
        var ok = grupos[0].Item1 is int gid ? UpdateResource(u, RT_GROUP_ICON, (IntPtr)gid, lang, g, (uint)g.Length) : UpdateResource(u, RT_GROUP_ICON, (string)grupos[0].Item1, lang, g, (uint)g.Length);
        if (!ok || !EndUpdateResource(u, false)) { Console.Error.WriteLine("falhou ao gravar: " + Marshal.GetLastWin32Error()); return 1; }
        Console.WriteLine("icone trocado (" + grupos[0].Item1 + ", " + n + " tamanhos)"); return 0;
    }
}
