// DiskStorage v1.1 — mostra o que ocupa espaço no disco e ajuda a liberar.
// Interface em português e inglês (detecta o idioma do Windows; dá para trocar no topo da janela).
// Compatível com o compilador C# 5 que já vem no Windows (.NET Framework 4.x).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("DiskStorage")]
[assembly: System.Reflection.AssemblyDescription("Mostra o que ocupa espaço no disco e ajuda a liberar")]
[assembly: System.Reflection.AssemblyProduct("DiskStorage")]
[assembly: System.Reflection.AssemblyCompany("Luc Niemann")]
[assembly: System.Reflection.AssemblyCopyright("Luc Niemann 2026")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

namespace DiskStorage
{
    // ---------------------------------------------------------------- idioma

    static class L
    {
        public static bool EN;

        /// Devolve o texto no idioma atual.
        public static string T(string pt, string en) { return EN ? en : pt; }

        const string CHAVE = @"Software\DiskStorage";

        /// Idioma salvo pelo usuário; se não houver, segue o idioma do Windows.
        public static void Carregar()
        {
            string salvo = null;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(CHAVE))
                    if (k != null) salvo = k.GetValue("Idioma") as string;
            }
            catch { }
            if (salvo == "pt" || salvo == "en") EN = salvo == "en";
            else EN = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "pt";
            Aplicar();
        }

        public static void Salvar(bool en)
        {
            EN = en;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(CHAVE))
                    k.SetValue("Idioma", en ? "en" : "pt");
            }
            catch { }
            Aplicar();
        }

        /// Ajusta o formato de números (109,8 GB x 109.8 GB) para o idioma escolhido.
        static void Aplicar()
        {
            var c = new CultureInfo(EN ? "en-US" : "pt-BR");
            Thread.CurrentThread.CurrentCulture = c;
            Thread.CurrentThread.CurrentUICulture = c;
            CultureInfo.DefaultThreadCurrentCulture = c;
            CultureInfo.DefaultThreadCurrentUICulture = c;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            L.Carregar();
            // Precisa de administrador para ler/apagar pastas do sistema.
            if (!EhAdmin())
            {
                try
                {
                    var psi = new ProcessStartInfo(Application.ExecutablePath);
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch
                {
                    MessageBox.Show(L.T("O DiskStorage precisa ser aberto como administrador.",
                        "DiskStorage needs to be run as administrator."), "DiskStorage",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Ao trocar de idioma, a janela é recriada já no idioma novo (sem pedir administrador de novo).
            while (true)
            {
                var f = new MainForm();
                Application.Run(f);
                if (!f.TrocouIdioma) break;
            }
        }

        static bool EhAdmin()
        {
            try
            {
                var p = new WindowsPrincipal(WindowsIdentity.GetCurrent());
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    // ---------------------------------------------------------------- utilidades

    static class Util
    {
        public static string Tam(long b)
        {
            if (b < 0) return "?";
            double v = b;
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return (i == 0 ? v.ToString("0") : v.ToString(v >= 100 ? "0" : "0.0")) + " " + u[i];
        }

        public static long TamanhoPasta(string path)
        {
            long total = 0;
            try
            {
                var di = new DirectoryInfo(path);
                if (!di.Exists) return 0;
                foreach (var e in di.GetFileSystemInfos())
                {
                    try
                    {
                        if ((e.Attributes & FileAttributes.Directory) != 0)
                        {
                            if ((e.Attributes & FileAttributes.ReparsePoint) == 0) total += TamanhoPasta(e.FullName);
                        }
                        else total += ((FileInfo)e).Length;
                    }
                    catch { }
                }
            }
            catch { }
            return total;
        }

        public static long TamanhoArquivo(string path)
        {
            try { var f = new FileInfo(path); return f.Exists ? f.Length : 0; } catch { return 0; }
        }

        /// Apaga arquivos e subpastas; continua mesmo se algo estiver em uso.
        /// Atalhos de pasta (junctions) são removidos sem entrar neles.
        public static void ApagarConteudo(string path, ref int erros)
        {
            DirectoryInfo di;
            try { di = new DirectoryInfo(path); if (!di.Exists) return; } catch { erros++; return; }
            FileSystemInfo[] itens;
            try { itens = di.GetFileSystemInfos(); } catch { erros++; return; }
            foreach (var e in itens)
            {
                try
                {
                    if ((e.Attributes & FileAttributes.Directory) != 0)
                    {
                        if ((e.Attributes & FileAttributes.ReparsePoint) != 0) { Directory.Delete(e.FullName, false); continue; }
                        ApagarConteudo(e.FullName, ref erros);
                        try { e.Attributes = FileAttributes.Normal; Directory.Delete(e.FullName, false); } catch { erros++; }
                    }
                    else
                    {
                        e.Attributes = FileAttributes.Normal;
                        e.Delete();
                    }
                }
                catch { erros++; }
            }
        }

        public static void ApagarPasta(string path, ref int erros)
        {
            try
            {
                var di = new DirectoryInfo(path);
                if (!di.Exists) return;
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) { Directory.Delete(path, false); return; }
            }
            catch { erros++; return; }
            ApagarConteudo(path, ref erros);
            try { new DirectoryInfo(path).Attributes = FileAttributes.Normal; Directory.Delete(path, false); } catch { erros++; }
        }

        public static string Rodar(string exe, string args, int timeoutMs)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (var p = Process.Start(psi))
                {
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return L.T("(tempo esgotado)", "(timed out)"); }
                    return (outTask.Result + errTask.Result).Trim();
                }
            }
            catch (Exception ex) { return L.T("erro: ", "error: ") + ex.Message; }
        }

        public static List<string> PerfisDeUsuario()
        {
            var lista = new List<string>();
            try
            {
                string users = Path.Combine(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "Users");
                foreach (var d in new DirectoryInfo(users).GetDirectories())
                {
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (Directory.Exists(Path.Combine(d.FullName, "AppData"))) lista.Add(d.FullName);
                }
            }
            catch { }
            return lista;
        }
    }

    // ---------------------------------------------------------------- análise

    class DirNode
    {
        public string Path;
        public string Name;
        public long Size;
        public long Files;
        public DirNode Parent;
        public List<DirNode> Children = new List<DirNode>();
    }

    class FileEntry
    {
        public string Path;
        public long Size;
    }

    class Scanner
    {
        public long Arquivos;
        public string Atual = "";
        public volatile bool Cancelar;
        public List<FileEntry> Maiores = new List<FileEntry>();
        const int MAX_MAIORES = 200;
        long minimoMaiores = 0;

        public DirNode Analisar(string raiz)
        {
            var n = new DirNode();
            n.Path = raiz; n.Name = raiz;
            Varre(n);
            Maiores = Maiores.OrderByDescending(f => f.Size).ToList();
            return n;
        }

        void Varre(DirNode node)
        {
            Atual = node.Path;
            FileSystemInfo[] itens;
            try { itens = new DirectoryInfo(node.Path).GetFileSystemInfos(); }
            catch { return; }
            foreach (var e in itens)
            {
                if (Cancelar) return;
                try
                {
                    if ((e.Attributes & FileAttributes.Directory) != 0)
                    {
                        if ((e.Attributes & FileAttributes.ReparsePoint) != 0) continue; // evita contar duas vezes
                        var c = new DirNode();
                        c.Path = e.FullName; c.Name = e.Name; c.Parent = node;
                        Varre(c);
                        node.Children.Add(c);
                        node.Size += c.Size;
                        node.Files += c.Files;
                    }
                    else
                    {
                        long len = ((FileInfo)e).Length;
                        node.Size += len;
                        node.Files++;
                        Arquivos++;
                        Registra(e.FullName, len);
                    }
                }
                catch { }
            }
        }

        void Registra(string path, long len)
        {
            if (Maiores.Count < MAX_MAIORES)
            {
                var f = new FileEntry(); f.Path = path; f.Size = len;
                Maiores.Add(f);
                if (Maiores.Count == MAX_MAIORES) minimoMaiores = Maiores.Min(x => x.Size);
                return;
            }
            if (len <= minimoMaiores) return;
            int idx = 0;
            for (int i = 1; i < Maiores.Count; i++) if (Maiores[i].Size < Maiores[idx].Size) idx = i;
            Maiores[idx].Path = path; Maiores[idx].Size = len;
            minimoMaiores = Maiores.Min(x => x.Size);
        }
    }

    // ---------------------------------------------------------------- programas instalados

    class Programa
    {
        public string Nome, Editor, Versao, Data, Desinstalar, Local;
        public long Tamanho = -1;
    }

    static class Programas
    {
        public static List<Programa> Listar()
        {
            var lista = new List<Programa>();
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Le(RegistryHive.LocalMachine, RegistryView.Registry64, lista, vistos);
            Le(RegistryHive.LocalMachine, RegistryView.Registry32, lista, vistos);
            Le(RegistryHive.CurrentUser, RegistryView.Default, lista, vistos);
            return lista;
        }

        static void Le(RegistryHive hive, RegistryView view, List<Programa> lista, HashSet<string> vistos)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, view))
                using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (k == null) return;
                    foreach (var nome in k.GetSubKeyNames())
                    {
                        try
                        {
                            using (var s = k.OpenSubKey(nome))
                            {
                                if (s == null) continue;
                                string dn = s.GetValue("DisplayName") as string;
                                if (string.IsNullOrWhiteSpace(dn)) continue;
                                object sc = s.GetValue("SystemComponent");
                                if (sc is int && (int)sc == 1) continue;
                                if (s.GetValue("ParentKeyName") != null) continue; // atualizações
                                string un = s.GetValue("UninstallString") as string;
                                if (string.IsNullOrWhiteSpace(un)) continue;
                                string chave = dn + "|" + (s.GetValue("DisplayVersion") as string);
                                if (!vistos.Add(chave)) continue;
                                var p = new Programa();
                                p.Nome = dn.Trim();
                                p.Editor = (s.GetValue("Publisher") as string) ?? "";
                                p.Versao = (s.GetValue("DisplayVersion") as string) ?? "";
                                p.Desinstalar = un;
                                p.Local = (s.GetValue("InstallLocation") as string) ?? "";
                                string d = (s.GetValue("InstallDate") as string) ?? "";
                                p.Data = d.Length == 8 ? d.Substring(0, 4) + "-" + d.Substring(4, 2) + "-" + d.Substring(6, 2) : ""; // aaaa-mm-dd (ordena fácil)
                                object es = s.GetValue("EstimatedSize");
                                if (es is int) p.Tamanho = (long)(int)es * 1024L;
                                lista.Add(p);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        public static void Desinstalar(Programa p)
        {
            string cmd = p.Desinstalar.Trim();
            // MsiExec /I{...} abre o instalador; /X é o que desinstala.
            if (cmd.StartsWith("MsiExec", StringComparison.OrdinalIgnoreCase))
                cmd = System.Text.RegularExpressions.Regex.Replace(cmd, @"\s/I\s*\{", " /X{",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var psi = new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            Process.Start(psi);
        }
    }

    // ---------------------------------------------------------------- limpeza rápida

    class ItemLimpeza
    {
        public string Nome;
        public string Descricao;
        public bool Marcado;
        public Func<long> Medir;            // -1 = não dá para estimar
        public Action<Action<string>> Executar;
        public long Estimado = -2;          // -2 = ainda não medido
    }

    static class Limpeza
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        static string Win { get { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); } }
        static string Raiz { get { return Path.GetPathRoot(Win); } }
        static string ProgData { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); } }

        static List<string> PastasPorUsuario(params string[] relativas)
        {
            var l = new List<string>();
            foreach (var u in Util.PerfisDeUsuario())
                foreach (var r in relativas) l.Add(Path.Combine(u, r));
            return l;
        }

        static long Soma(IEnumerable<string> pastas)
        {
            long t = 0;
            foreach (var p in pastas) t += Util.TamanhoPasta(p);
            return t;
        }

        static void LimparPastas(IEnumerable<string> pastas, Action<string> log)
        {
            int erros = 0;
            foreach (var p in pastas) if (Directory.Exists(p)) Util.ApagarConteudo(p, ref erros);
            if (erros > 0) log("   " + erros + L.T(" item(ns) em uso foram ignorados (normal).", " item(s) in use were skipped (normal)."));
        }

        static List<string> CachesNavegadores()
        {
            var l = new List<string>();
            string[] bases = {
                @"AppData\Local\Google\Chrome\User Data",
                @"AppData\Local\Microsoft\Edge\User Data",
                @"AppData\Local\BraveSoftware\Brave-Browser\User Data",
                @"AppData\Local\Epic Privacy Browser\User Data",
                @"AppData\Local\Opera Software"
            };
            string[] caches = { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" };
            foreach (var u in Util.PerfisDeUsuario())
            {
                foreach (var b in bases)
                {
                    string bp = Path.Combine(u, b);
                    if (!Directory.Exists(bp)) continue;
                    try
                    {
                        foreach (var perfil in Directory.GetDirectories(bp))
                            foreach (var c in caches)
                            {
                                string cp = Path.Combine(perfil, c);
                                if (Directory.Exists(cp)) l.Add(cp);
                            }
                    }
                    catch { }
                }
                string ff = Path.Combine(u, @"AppData\Local\Mozilla\Firefox\Profiles");
                if (Directory.Exists(ff))
                {
                    try
                    {
                        foreach (var perfil in Directory.GetDirectories(ff))
                        {
                            string cp = Path.Combine(perfil, "cache2");
                            if (Directory.Exists(cp)) l.Add(cp);
                        }
                    }
                    catch { }
                }
            }
            return l;
        }

        public static List<ItemLimpeza> Itens()
        {
            var lista = new List<ItemLimpeza>();
            ItemLimpeza it;

            it = new ItemLimpeza();
            it.Nome = L.T("Arquivos temporários dos usuários", "User temporary files");
            it.Descricao = L.T("Pasta Temp de cada usuário do PC. Itens em uso são pulados.", "Temp folder of each user on this PC. Items in use are skipped.");
            it.Marcado = true;
            it.Medir = () => Soma(PastasPorUsuario(@"AppData\Local\Temp"));
            it.Executar = log => LimparPastas(PastasPorUsuario(@"AppData\Local\Temp"), log);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Temporários do Windows", "Windows temporary files");
            it.Descricao = L.T(@"Pasta Windows\Temp.", @"Windows\Temp folder.");
            it.Marcado = true;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(Win, "Temp"));
            it.Executar = log => LimparPastas(new[] { Path.Combine(Win, "Temp") }, log);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Cache do Windows Update", "Windows Update cache");
            it.Descricao = L.T("Atualizações já baixadas/instaladas. O Windows baixa de novo se precisar.", "Updates already downloaded/installed. Windows downloads them again if needed.");
            it.Marcado = true;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(Win, @"SoftwareDistribution\Download"));
            it.Executar = log =>
            {
                Util.Rodar("net.exe", "stop wuauserv", 60000);
                Util.Rodar("net.exe", "stop bits", 60000);
                LimparPastas(new[] { Path.Combine(Win, @"SoftwareDistribution\Download") }, log);
                Util.Rodar("net.exe", "start bits", 60000);
                Util.Rodar("net.exe", "start wuauserv", 60000);
            };
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Cache de Otimização de Entrega", "Delivery Optimization cache");
            it.Descricao = L.T("Pedaços de atualizações compartilhados entre PCs.", "Pieces of updates shared between PCs.");
            it.Marcado = true;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"));
            it.Executar = log =>
            {
                string r = Util.Rodar("powershell.exe", "-NoProfile -Command \"Delete-DeliveryOptimizationCache -Force\"", 300000);
                if (r.Length > 0) log("   " + r);
            };
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Relatórios de erro do Windows", "Windows error reports");
            it.Descricao = L.T("Relatórios de travamentos já enviados ou antigos.", "Crash reports already sent or old.");
            it.Marcado = true;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(ProgData, @"Microsoft\Windows\WER")) + Soma(PastasPorUsuario(@"AppData\Local\Microsoft\Windows\WER"));
            it.Executar = log =>
            {
                var p = new List<string> { Path.Combine(ProgData, @"Microsoft\Windows\WER") };
                p.AddRange(PastasPorUsuario(@"AppData\Local\Microsoft\Windows\WER"));
                LimparPastas(p, log);
            };
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Despejos de memória (dumps)", "Memory dumps");
            it.Descricao = L.T("Arquivos gerados em telas azuis e travamentos de programas.", "Files created by blue screens and program crashes.");
            it.Marcado = true;
            it.Medir = () => Util.TamanhoArquivo(Path.Combine(Win, "MEMORY.DMP")) + Util.TamanhoPasta(Path.Combine(Win, "Minidump"))
                             + Soma(PastasPorUsuario(@"AppData\Local\CrashDumps")) + Util.TamanhoPasta(Path.Combine(Win, "LiveKernelReports"));
            it.Executar = log =>
            {
                try { File.Delete(Path.Combine(Win, "MEMORY.DMP")); } catch { }
                var p = new List<string> { Path.Combine(Win, "Minidump"), Path.Combine(Win, "LiveKernelReports") };
                p.AddRange(PastasPorUsuario(@"AppData\Local\CrashDumps"));
                LimparPastas(p, log);
            };
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Lixeira", "Recycle Bin");
            it.Descricao = L.T("Esvazia a lixeira de todos os discos.", "Empties the Recycle Bin on all drives.");
            it.Marcado = true;
            it.Medir = () =>
            {
                var info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                return SHQueryRecycleBin(null, ref info) == 0 ? info.i64Size : -1;
            };
            it.Executar = log => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Cache dos navegadores", "Browser caches");
            it.Descricao = L.T("Chrome, Edge, Brave, Epic, Opera e Firefox. Feche os navegadores antes. Não apaga senhas, favoritos nem histórico.", "Chrome, Edge, Brave, Epic, Opera and Firefox. Close the browsers first. Does not delete passwords, bookmarks or history.");
            it.Marcado = false;
            it.Medir = () => Soma(CachesNavegadores());
            it.Executar = log => LimparPastas(CachesNavegadores(), log);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Desligar hibernação (hiberfil.sys)", "Turn off hibernation (hiberfil.sys)");
            it.Descricao = L.T("Apaga o arquivo de hibernação. O PC deixa de hibernar e de usar a \"inicialização rápida\".", "Deletes the hibernation file. The PC will no longer hibernate or use \"fast startup\".");
            it.Marcado = false;
            it.Medir = () => Util.TamanhoArquivo(Path.Combine(Raiz, "hiberfil.sys"));
            it.Executar = log => Util.Rodar("powercfg.exe", "/h off", 60000);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Restos de atualização do Windows", "Leftover Windows update files");
            it.Descricao = L.T("Windows.old e pastas $WINDOWS.~BT / $Windows.~WS. Depois disso não dá para voltar à versão anterior do Windows.", "Windows.old and $WINDOWS.~BT / $Windows.~WS folders. After this you can't go back to the previous Windows version.");
            it.Marcado = false;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(Raiz, "Windows.old")) + Util.TamanhoPasta(Path.Combine(Raiz, "$WINDOWS.~BT"))
                             + Util.TamanhoPasta(Path.Combine(Raiz, "$Windows.~WS"));
            it.Executar = log =>
            {
                foreach (var nome in new[] { "Windows.old", "$WINDOWS.~BT", "$Windows.~WS" })
                {
                    string p = Path.Combine(Raiz, nome);
                    if (!Directory.Exists(p)) continue;
                    log(L.T("   Tomando posse de ", "   Taking ownership of ") + p + L.T(" (pode demorar)...", " (this may take a while)..."));
                    Util.Rodar("takeown.exe", "/F \"" + p + "\" /R /A /D S", 1800000);
                    Util.Rodar("takeown.exe", "/F \"" + p + "\" /R /A /D Y", 1800000);
                    Util.Rodar("icacls.exe", "\"" + p + "\" /grant *S-1-5-32-544:F /T /C /Q", 1800000);
                    int erros = 0;
                    Util.ApagarPasta(p, ref erros);
                    Util.Rodar("cmd.exe", "/c rd /s /q \"" + p + "\"", 1800000);
                    if (Directory.Exists(p)) log(L.T("   Não foi possível apagar tudo de ", "   Could not delete everything in ") + p);
                }
            };
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = L.T("Limpeza de componentes do Windows (WinSxS)", "Windows component cleanup (WinSxS)");
            it.Descricao = L.T("Remove versões antigas de componentes deixadas por atualizações (DISM). Pode levar de 5 a 30 minutos.", "Removes old component versions left by updates (DISM). May take 5 to 30 minutes.");
            it.Marcado = false;
            it.Medir = () => -1;
            it.Executar = log =>
            {
                log(L.T("   Rodando DISM, aguarde...", "   Running DISM, please wait..."));
                string r = Util.Rodar("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", 3600000);
                var linhas = r.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                if (linhas.Count > 0) log("   " + linhas[linhas.Count - 1]);
            };
            lista.Add(it);

            return lista;
        }
    }

    // ---------------------------------------------------------------- janela

    class MainForm : Form
    {
        ComboBox cbDisco;
        Label lblDisco;
        ProgressBar barDisco;

        // pastas
        Button btnAnalisar, btnVoltar, btnExplorer, btnApagarPasta;
        Label lblCaminho, lblStatus;
        ListView lvPastas;
        DirNode raiz, atual;
        Scanner scanner;
        System.Windows.Forms.Timer timer;

        // maiores arquivos
        ListView lvArquivos;
        Button btnAbrirArq, btnApagarArq;

        // programas
        ListView lvProgramas;
        Button btnCarregarProg, btnDesinstalar;
        Label lblProg;

        // limpeza
        ListView lvLimpeza;
        Button btnMedir, btnLimpar;
        TextBox txtLog;
        List<ItemLimpeza> itensLimpeza;

        /// true quando o usuário trocou o idioma: o Program recria a janela no idioma novo.
        public bool TrocouIdioma;

        static string NOTA { get { return L.T("Obs.: a pasta Windows pode parecer maior do que realmente ocupa, porque o Windows reaproveita arquivos (WinSxS).",
                                              "Note: the Windows folder may look bigger than the space it really uses, because Windows reuses files (WinSxS)."); } }

        public MainForm()
        {
            Text = "DiskStorage v1.1";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Font = new Font("Segoe UI", 9f);
            Size = new Size(1000, 680);
            MinimumSize = new Size(800, 520);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;

            // ---- topo: disco
            var topo = new TableLayoutPanel();
            topo.Dock = DockStyle.Top;
            topo.Height = 70;
            topo.Padding = new Padding(10, 8, 10, 4);
            topo.ColumnCount = 3;
            topo.RowCount = 2;
            topo.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            topo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topo.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));

            cbDisco = new ComboBox();
            cbDisco.DropDownStyle = ComboBoxStyle.DropDownList;
            cbDisco.Dock = DockStyle.Fill;
            foreach (var d in DriveInfo.GetDrives())
                if (d.DriveType == DriveType.Fixed && d.IsReady) cbDisco.Items.Add(d.Name);
            if (cbDisco.Items.Count > 0) cbDisco.SelectedIndex = 0;
            cbDisco.SelectedIndexChanged += (s, e) => { AtualizaDisco(); };

            barDisco = new ProgressBar();
            barDisco.Dock = DockStyle.Fill;
            barDisco.Maximum = 1000;

            var btnAtualizar = new Button();
            btnAtualizar.Text = L.T("Atualizar", "Refresh");
            btnAtualizar.Dock = DockStyle.Fill;
            btnAtualizar.Click += (s, e) => AtualizaDisco();

            lblDisco = new Label();
            lblDisco.Dock = DockStyle.Fill;
            lblDisco.TextAlign = ContentAlignment.MiddleLeft;

            topo.Controls.Add(cbDisco, 0, 0);
            topo.Controls.Add(barDisco, 1, 0);
            topo.Controls.Add(btnAtualizar, 2, 0);
            topo.Controls.Add(lblDisco, 1, 1);

            // seletor de idioma
            var cbIdioma = new ComboBox();
            cbIdioma.DropDownStyle = ComboBoxStyle.DropDownList;
            cbIdioma.Dock = DockStyle.Fill;
            cbIdioma.Items.Add("Português");
            cbIdioma.Items.Add("English");
            cbIdioma.SelectedIndex = L.EN ? 1 : 0;
            cbIdioma.SelectedIndexChanged += (s, e) =>
            {
                bool en = cbIdioma.SelectedIndex == 1;
                if (en == L.EN) return;
                if (scanner != null || raiz != null)
                {
                    var r = MessageBox.Show(L.T("Trocar o idioma reinicia a janela e a análise atual será perdida. Continuar?",
                                                "Changing the language restarts the window and the current scan will be lost. Continue?"),
                                            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r != DialogResult.Yes) { cbIdioma.SelectedIndex = L.EN ? 1 : 0; return; }
                    if (scanner != null) scanner.Cancelar = true;
                }
                L.Salvar(en);
                TrocouIdioma = true;
                Close();
            };
            topo.Controls.Add(cbIdioma, 2, 1);

            var abas = new TabControl();
            abas.Dock = DockStyle.Fill;
            abas.TabPages.Add(CriaAbaPastas());
            abas.TabPages.Add(CriaAbaArquivos());
            abas.TabPages.Add(CriaAbaProgramas());
            abas.TabPages.Add(CriaAbaLimpeza());

            Controls.Add(abas);
            Controls.Add(topo);

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 300;
            timer.Tick += (s, e) =>
            {
                if (scanner != null)
                    lblStatus.Text = L.T("Analisando... ", "Scanning... ") + scanner.Arquivos.ToString("N0") + L.T(" arquivos — ", " files — ") + Encurta(scanner.Atual, 90);
            };

            AtualizaDisco();
        }

        string Disco { get { return cbDisco.SelectedItem as string ?? "C:\\"; } }

        static string Encurta(string s, int max)
        {
            if (s == null) return "";
            return s.Length <= max ? s : "..." + s.Substring(s.Length - max + 3);
        }

        void AtualizaDisco()
        {
            try
            {
                var d = new DriveInfo(Disco);
                long usado = d.TotalSize - d.TotalFreeSpace;
                barDisco.Value = (int)(1000L * usado / Math.Max(1, d.TotalSize));
                lblDisco.Text = L.T("Usado ", "Used ") + Util.Tam(usado) + L.T(" de ", " of ") + Util.Tam(d.TotalSize)
                                + L.T("  —  Livre: ", "  —  Free: ") + Util.Tam(d.TotalFreeSpace)
                                + (d.TotalFreeSpace < d.TotalSize / 20 ? L.T("   ⚠ pouco espaço livre", "   ⚠ low disk space") : "");
                lblDisco.ForeColor = d.TotalFreeSpace < d.TotalSize / 20 ? Color.Firebrick : SystemColors.ControlText;
            }
            catch (Exception ex) { lblDisco.Text = L.T("Erro ao ler o disco: ", "Error reading the disk: ") + ex.Message; }
        }

        static Button Botao(string texto, int largura)
        {
            var b = new Button();
            b.Text = texto;
            b.AutoSize = true;
            b.MinimumSize = new Size(largura, 30);
            b.Margin = new Padding(0, 0, 6, 0);
            return b;
        }

        static FlowLayoutPanel Barra()
        {
            var f = new FlowLayoutPanel();
            f.Dock = DockStyle.Top;
            f.Height = 40;
            f.Padding = new Padding(4, 5, 4, 0);
            f.WrapContents = false;
            return f;
        }

        static ListView Lista(params object[] colunas)
        {
            var lv = new ListView();
            lv.Dock = DockStyle.Fill;
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.GridLines = true;
            lv.HideSelection = false;
            for (int i = 0; i < colunas.Length; i += 2)
                lv.Columns.Add((string)colunas[i], (int)colunas[i + 1]);
            return lv;
        }

        // ============================================================ aba Pastas

        TabPage CriaAbaPastas()
        {
            var tp = new TabPage(L.T("Pastas", "Folders"));
            var barra = Barra();
            btnAnalisar = Botao(L.T("Analisar disco", "Analyze disk"), 120);
            btnVoltar = Botao(L.T("◀ Voltar", "◀ Back"), 80);
            btnExplorer = Botao(L.T("Abrir no Explorer", "Open in Explorer"), 120);
            btnApagarPasta = Botao(L.T("Apagar pasta selecionada", "Delete selected folder"), 160);
            btnVoltar.Enabled = btnExplorer.Enabled = btnApagarPasta.Enabled = false;
            barra.Controls.AddRange(new Control[] { btnAnalisar, btnVoltar, btnExplorer, btnApagarPasta });

            lblCaminho = new Label();
            lblCaminho.Dock = DockStyle.Top;
            lblCaminho.Height = 24;
            lblCaminho.Padding = new Padding(6, 4, 0, 0);
            lblCaminho.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblCaminho.Text = L.T("Clique em \"Analisar disco\". Depois, dê dois cliques numa pasta para entrar nela.",
                                  "Click \"Analyze disk\". Then double-click a folder to go into it.");

            lvPastas = Lista(L.T("Pasta", "Folder"), 420, L.T("Tamanho", "Size"), 100, L.T("% da pasta atual", "% of current folder"), 130, L.T("Arquivos", "Files"), 100);
            lvPastas.Columns[1].TextAlign = HorizontalAlignment.Right;
            lvPastas.Columns[2].TextAlign = HorizontalAlignment.Right;
            lvPastas.Columns[3].TextAlign = HorizontalAlignment.Right;
            lvPastas.DoubleClick += (s, e) => EntrarSelecionada();
            lvPastas.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) EntrarSelecionada();
                if (e.KeyCode == Keys.Back) Voltar();
            };

            lblStatus = new Label();
            lblStatus.Dock = DockStyle.Bottom;
            lblStatus.Height = 24;
            lblStatus.Padding = new Padding(6, 4, 0, 0);
            lblStatus.Text = NOTA;

            btnAnalisar.Click += (s, e) => Analisar();
            btnVoltar.Click += (s, e) => Voltar();
            btnExplorer.Click += (s, e) =>
            {
                var n = Selecionada() ?? atual;
                if (n != null) Process.Start("explorer.exe", "\"" + n.Path + "\"");
            };
            btnApagarPasta.Click += (s, e) => ApagarSelecionada();

            tp.Controls.Add(lvPastas);
            tp.Controls.Add(lblStatus);
            tp.Controls.Add(lblCaminho);
            tp.Controls.Add(barra);
            return tp;
        }

        void Analisar()
        {
            if (scanner != null)
            {
                scanner.Cancelar = true;
                return;
            }
            string disco = Disco;
            scanner = new Scanner();
            var sc = scanner;
            btnAnalisar.Text = L.T("Parar", "Stop");
            btnVoltar.Enabled = btnExplorer.Enabled = btnApagarPasta.Enabled = false;
            lvPastas.Items.Clear();
            timer.Start();
            Task.Factory.StartNew(() => sc.Analisar(disco)).ContinueWith(t =>
            {
                timer.Stop();
                scanner = null;
                btnAnalisar.Text = L.T("Analisar disco", "Analyze disk");
                if (t.IsFaulted)
                {
                    lblStatus.Text = L.T("Erro na análise: ", "Scan error: ") + t.Exception.GetBaseException().Message;
                    return;
                }
                raiz = t.Result;
                Mostra(raiz);
                PreencheArquivos(sc.Maiores);
                lblStatus.Text = (sc.Cancelar ? L.T("Análise interrompida (resultado parcial): ", "Scan stopped (partial result): ")
                                              : L.T("Análise concluída: ", "Scan finished: "))
                                 + sc.Arquivos.ToString("N0") + L.T(" arquivos, ", " files, ") + Util.Tam(raiz.Size) + ".  " + NOTA;
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void Mostra(DirNode n)
        {
            atual = n;
            lvPastas.BeginUpdate();
            lvPastas.Items.Clear();
            long somaFilhos = 0;
            foreach (var c in n.Children.OrderByDescending(x => x.Size))
            {
                somaFilhos += c.Size;
                var it = new ListViewItem(new[]
                {
                    c.Name,
                    Util.Tam(c.Size),
                    n.Size > 0 ? (100.0 * c.Size / n.Size).ToString("0.0") + " %" : "",
                    c.Files.ToString("N0")
                });
                it.Tag = c;
                if (n.Size > 0 && c.Size * 10 >= n.Size) it.ForeColor = Color.Firebrick;
                lvPastas.Items.Add(it);
            }
            long soltos = n.Size - somaFilhos;
            if (soltos > 0)
            {
                var it = new ListViewItem(new[] { L.T("(arquivos soltos nesta pasta)", "(files directly in this folder)"), Util.Tam(soltos),
                    n.Size > 0 ? (100.0 * soltos / n.Size).ToString("0.0") + " %" : "", "" });
                it.ForeColor = Color.DimGray;
                lvPastas.Items.Add(it);
            }
            lvPastas.EndUpdate();
            lblCaminho.Text = n.Path + "   (" + Util.Tam(n.Size) + ")";
            btnVoltar.Enabled = n.Parent != null;
            btnExplorer.Enabled = true;
            btnApagarPasta.Enabled = true;
        }

        DirNode Selecionada()
        {
            if (lvPastas.SelectedItems.Count == 0) return null;
            return lvPastas.SelectedItems[0].Tag as DirNode;
        }

        void EntrarSelecionada()
        {
            var n = Selecionada();
            if (n != null && n.Children.Count > 0) Mostra(n);
        }

        void Voltar()
        {
            if (atual != null && atual.Parent != null) Mostra(atual.Parent);
        }

        bool Protegida(string path, out string motivo)
        {
            motivo = null;
            string p = path.TrimEnd('\\');
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
            string raizDisco = Path.GetPathRoot(p).TrimEnd('\\');
            var exatas = new List<string>
            {
                raizDisco,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Path.Combine(raizDisco + "\\", "Users"),
                Path.Combine(raizDisco + "\\", "Recovery"),
                Path.Combine(raizDisco + "\\", "Boot"),
                Path.Combine(raizDisco + "\\", "System Volume Information"),
                Path.Combine(raizDisco + "\\", "$Recycle.Bin")
            };
            foreach (var u in Util.PerfisDeUsuario())
            {
                exatas.Add(u);
                exatas.Add(Path.Combine(u, "AppData"));
                exatas.Add(Path.Combine(u, @"AppData\Local"));
                exatas.Add(Path.Combine(u, @"AppData\Roaming"));
            }
            foreach (var e in exatas)
                if (!string.IsNullOrEmpty(e) && string.Equals(p, e.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    motivo = L.T("Esta é uma pasta essencial do sistema e não pode ser apagada inteira. Entre nela e apague só o que não precisa.",
                                  "This is an essential system folder and can't be deleted as a whole. Go into it and delete only what you don't need.");
                    return true;
                }
            if (p.Equals(win, StringComparison.OrdinalIgnoreCase) || p.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase))
            {
                motivo = L.T("Pastas dentro do Windows não podem ser apagadas por aqui. Use a aba \"Limpeza rápida\", que limpa as partes seguras do Windows.",
                              "Folders inside Windows can't be deleted here. Use the \"Quick cleanup\" tab, which cleans the safe parts of Windows.");
                return true;
            }
            return false;
        }

        void ApagarSelecionada()
        {
            var n = Selecionada();
            if (n == null) { MessageBox.Show(L.T("Selecione uma pasta da lista.", "Select a folder from the list."), Text); return; }
            string motivo;
            if (Protegida(n.Path, out motivo)) { MessageBox.Show(motivo, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            string aviso = L.T("Apagar DEFINITIVAMENTE esta pasta?", "PERMANENTLY delete this folder?") + "\n\n" + n.Path
                           + "\n\n" + L.T("Tamanho: ", "Size: ") + Util.Tam(n.Size)
                           + "\n\n" + L.T("Não vai para a lixeira. Não tem como desfazer.", "It will not go to the Recycle Bin. This can't be undone.");
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (n.Path.StartsWith(pf, StringComparison.OrdinalIgnoreCase) || n.Path.StartsWith(pf86, StringComparison.OrdinalIgnoreCase))
                aviso += "\n\n" + L.T("ATENÇÃO: isto é pasta de programa. O ideal é desinstalar pela aba \"Programas\". Apague daqui só restos de programas já desinstalados.",
                                       "WARNING: this is a program folder. It is better to uninstall from the \"Programs\" tab. Delete from here only leftovers of programs already uninstalled.");
            if (MessageBox.Show(aviso, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            long livreAntes = LivreAgora();
            Cursor = Cursors.WaitCursor;
            Enabled = false;
            int erros = 0;
            string alvo = n.Path;
            Task.Factory.StartNew(() => { Util.ApagarPasta(alvo, ref erros); }).ContinueWith(t =>
            {
                Enabled = true;
                Cursor = Cursors.Default;
                long liberado = LivreAgora() - livreAntes;
                long restante = Directory.Exists(alvo) ? Util.TamanhoPasta(alvo) : 0;
                long removido = n.Size - restante;
                for (var p = n.Parent; p != null; p = p.Parent) p.Size -= removido;
                if (restante == 0 && n.Parent != null) n.Parent.Children.Remove(n);
                else n.Size = restante;
                Mostra(atual);
                AtualizaDisco();
                MessageBox.Show(L.T("Espaço liberado: ", "Space freed: ") + Util.Tam(Math.Max(0, liberado)) +
                    (erros > 0 ? "\n\n" + erros + L.T(" item(ns) não puderam ser apagados (em uso ou sem permissão). Feche o programa que usa a pasta e tente de novo.",
                                                       " item(s) could not be deleted (in use or no permission). Close the program using the folder and try again.") : ""),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        long LivreAgora()
        {
            try { return new DriveInfo(Disco).TotalFreeSpace; } catch { return 0; }
        }

        // ============================================================ aba Maiores arquivos

        TabPage CriaAbaArquivos()
        {
            var tp = new TabPage(L.T("Maiores arquivos", "Largest files"));
            var barra = Barra();
            btnAbrirArq = Botao(L.T("Mostrar no Explorer", "Show in Explorer"), 130);
            btnApagarArq = Botao(L.T("Apagar arquivo(s) selecionado(s)", "Delete selected file(s)"), 200);
            barra.Controls.AddRange(new Control[] { btnAbrirArq, btnApagarArq });
            var info = new Label();
            info.Text = L.T("Os 200 maiores arquivos encontrados na análise (aba Pastas → Analisar disco).",
                            "The 200 largest files found in the scan (Folders tab → Analyze disk).");
            info.AutoSize = true;
            info.Padding = new Padding(8, 7, 0, 0);
            barra.Controls.Add(info);

            lvArquivos = Lista(L.T("Arquivo", "File"), 300, L.T("Tamanho", "Size"), 90, L.T("Pasta", "Folder"), 520);
            lvArquivos.Columns[1].TextAlign = HorizontalAlignment.Right;
            lvArquivos.DoubleClick += (s, e) => MostrarArquivo();

            btnAbrirArq.Click += (s, e) => MostrarArquivo();
            btnApagarArq.Click += (s, e) => ApagarArquivos();

            tp.Controls.Add(lvArquivos);
            tp.Controls.Add(barra);
            return tp;
        }

        void PreencheArquivos(List<FileEntry> lista)
        {
            lvArquivos.BeginUpdate();
            lvArquivos.Items.Clear();
            foreach (var f in lista)
            {
                var it = new ListViewItem(new[] { Path.GetFileName(f.Path), Util.Tam(f.Size), Path.GetDirectoryName(f.Path) });
                it.Tag = f;
                lvArquivos.Items.Add(it);
            }
            lvArquivos.EndUpdate();
        }

        void MostrarArquivo()
        {
            if (lvArquivos.SelectedItems.Count == 0) return;
            var f = (FileEntry)lvArquivos.SelectedItems[0].Tag;
            Process.Start("explorer.exe", "/select,\"" + f.Path + "\"");
        }

        void ApagarArquivos()
        {
            if (lvArquivos.SelectedItems.Count == 0) { MessageBox.Show(L.T("Selecione um ou mais arquivos.", "Select one or more files."), Text); return; }
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var sel = lvArquivos.SelectedItems.Cast<ListViewItem>().ToList();
            var arquivos = new List<FileEntry>();
            foreach (var it in sel)
            {
                var f = (FileEntry)it.Tag;
                string nome = Path.GetFileName(f.Path).ToLowerInvariant();
                bool sistema = f.Path.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase)
                               || nome == "pagefile.sys" || nome == "hiberfil.sys" || nome == "swapfile.sys"
                               || f.Path.IndexOf("System Volume Information", StringComparison.OrdinalIgnoreCase) >= 0;
                if (sistema)
                {
                    MessageBox.Show(L.T("Não é seguro apagar arquivos do sistema por aqui:", "It is not safe to delete system files from here:") + "\n" + f.Path +
                        "\n\n" + L.T("Para o hiberfil.sys, use a aba \"Limpeza rápida\" → Desligar hibernação.",
                                     "For hiberfil.sys, use the \"Quick cleanup\" tab → Turn off hibernation."), Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                arquivos.Add(f);
            }
            long total = arquivos.Sum(x => x.Size);
            if (MessageBox.Show(L.T("Apagar DEFINITIVAMENTE ", "PERMANENTLY delete ") + arquivos.Count + L.T(" arquivo(s), total ", " file(s), total ") + Util.Tam(total)
                    + "?\n\n" + L.T("Não vai para a lixeira.", "It will not go to the Recycle Bin."),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            int erros = 0;
            long livreAntes = LivreAgora();
            foreach (var it in sel)
            {
                var f = (FileEntry)it.Tag;
                try
                {
                    File.SetAttributes(f.Path, FileAttributes.Normal);
                    File.Delete(f.Path);
                    lvArquivos.Items.Remove(it);
                }
                catch { erros++; }
            }
            AtualizaDisco();
            MessageBox.Show(L.T("Espaço liberado: ", "Space freed: ") + Util.Tam(Math.Max(0, LivreAgora() - livreAntes)) +
                (erros > 0 ? "\n" + erros + L.T(" arquivo(s) não puderam ser apagados (em uso).", " file(s) could not be deleted (in use).") : "") +
                "\n\n" + L.T("Rode \"Analisar disco\" de novo para atualizar a aba Pastas.", "Run \"Analyze disk\" again to update the Folders tab."), Text);
        }

        // ============================================================ aba Programas

        TabPage CriaAbaProgramas()
        {
            var tp = new TabPage(L.T("Programas", "Programs"));
            var barra = Barra();
            btnCarregarProg = Botao(L.T("Carregar lista", "Load list"), 110);
            btnDesinstalar = Botao(L.T("Desinstalar selecionado", "Uninstall selected"), 160);
            lblProg = new Label();
            lblProg.AutoSize = true;
            lblProg.Padding = new Padding(8, 7, 0, 0);
            barra.Controls.AddRange(new Control[] { btnCarregarProg, btnDesinstalar, lblProg });

            lvProgramas = Lista(L.T("Programa", "Program"), 360, L.T("Tamanho", "Size"), 90, L.T("Editor", "Publisher"), 220, L.T("Instalado em", "Installed on"), 100, L.T("Versão", "Version"), 120);
            lvProgramas.Columns[1].TextAlign = HorizontalAlignment.Right;
            lvProgramas.ColumnClick += (s, e) => OrdenaProgramas(e.Column);
            lvProgramas.DoubleClick += (s, e) => DesinstalarSelecionado();

            btnCarregarProg.Click += (s, e) => CarregaProgramas();
            btnDesinstalar.Click += (s, e) => DesinstalarSelecionado();

            tp.Controls.Add(lvProgramas);
            tp.Controls.Add(barra);
            return tp;
        }

        List<Programa> programas = new List<Programa>();
        int ordemColuna = 1;
        bool ordemDesc = true;

        void CarregaProgramas()
        {
            btnCarregarProg.Enabled = false;
            lblProg.Text = L.T("Lendo programas instalados...", "Reading installed programs...");
            Task.Factory.StartNew(() =>
            {
                var l = Programas.Listar();
                // programas que não informam tamanho: mede a pasta de instalação, se houver
                foreach (var p in l)
                    if (p.Tamanho < 0 && !string.IsNullOrWhiteSpace(p.Local))
                    {
                        string loc = p.Local.Trim().Trim('"');
                        if (Directory.Exists(loc) && loc.TrimEnd('\\').Length > 3) p.Tamanho = Util.TamanhoPasta(loc);
                    }
                return l;
            }).ContinueWith(t =>
            {
                btnCarregarProg.Enabled = true;
                if (t.IsFaulted) { lblProg.Text = L.T("Erro ao ler a lista.", "Error reading the list."); return; }
                programas = t.Result;
                ordemColuna = 1; ordemDesc = true;
                PreencheProgramas();
                lblProg.Text = programas.Count + L.T(" programas. Clique no título da coluna para ordenar. Tamanho \"?\" = o programa não informa.",
                                                    " programs. Click a column title to sort. Size \"?\" = the program does not report it.");
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void OrdenaProgramas(int coluna)
        {
            if (coluna == ordemColuna) ordemDesc = !ordemDesc;
            else { ordemColuna = coluna; ordemDesc = coluna == 1; }
            PreencheProgramas();
        }

        void PreencheProgramas()
        {
            IEnumerable<Programa> q;
            switch (ordemColuna)
            {
                case 1: q = ordemDesc ? programas.OrderByDescending(p => p.Tamanho) : programas.OrderBy(p => p.Tamanho); break;
                case 2: q = ordemDesc ? programas.OrderByDescending(p => p.Editor) : programas.OrderBy(p => p.Editor); break;
                case 3: q = ordemDesc ? programas.OrderByDescending(p => p.Data) : programas.OrderBy(p => p.Data); break;
                case 4: q = ordemDesc ? programas.OrderByDescending(p => p.Versao) : programas.OrderBy(p => p.Versao); break;
                default: q = ordemDesc ? programas.OrderByDescending(p => p.Nome) : programas.OrderBy(p => p.Nome); break;
            }
            lvProgramas.BeginUpdate();
            lvProgramas.Items.Clear();
            foreach (var p in q)
            {
                var it = new ListViewItem(new[] { p.Nome, p.Tamanho >= 0 ? Util.Tam(p.Tamanho) : "?", p.Editor, DataTela(p.Data), p.Versao });
                it.Tag = p;
                if (p.Tamanho >= 1024L * 1024 * 1024) it.ForeColor = Color.Firebrick;
                lvProgramas.Items.Add(it);
            }
            lvProgramas.EndUpdate();
        }

        /// aaaa-mm-dd -> dd/mm/aaaa (português) ou mm/dd/yyyy (inglês)
        static string DataTela(string d)
        {
            if (string.IsNullOrEmpty(d) || d.Length != 10) return d ?? "";
            string a = d.Substring(0, 4), m = d.Substring(5, 2), dia = d.Substring(8, 2);
            return L.EN ? m + "/" + dia + "/" + a : dia + "/" + m + "/" + a;
        }

        void DesinstalarSelecionado()
        {
            if (lvProgramas.SelectedItems.Count == 0) { MessageBox.Show(L.T("Selecione um programa da lista.", "Select a program from the list."), Text); return; }
            var p = (Programa)lvProgramas.SelectedItems[0].Tag;
            if (MessageBox.Show(L.T("Abrir o desinstalador de:", "Open the uninstaller of:") + "\n\n" + p.Nome + "\n\n"
                    + L.T("Siga as telas do desinstalador. Quando terminar, clique em \"Carregar lista\" para atualizar.",
                          "Follow the uninstaller screens. When it finishes, click \"Load list\" to refresh."),
                    Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { Programas.Desinstalar(p); }
            catch (Exception ex) { MessageBox.Show(L.T("Não foi possível abrir o desinstalador: ", "Could not open the uninstaller: ") + ex.Message, Text); }
        }

        // ============================================================ aba Limpeza rápida

        TabPage CriaAbaLimpeza()
        {
            var tp = new TabPage(L.T("Limpeza rápida", "Quick cleanup"));
            var barra = Barra();
            btnMedir = Botao(L.T("Calcular espaço", "Calculate space"), 120);
            btnLimpar = Botao(L.T("Limpar selecionados", "Clean selected"), 150);
            barra.Controls.AddRange(new Control[] { btnMedir, btnLimpar });

            lvLimpeza = Lista(L.T("Item", "Item"), 300, L.T("Espaço", "Space"), 90, L.T("O que é", "What it is"), 560);
            lvLimpeza.CheckBoxes = true;
            lvLimpeza.Columns[1].TextAlign = HorizontalAlignment.Right;
            lvLimpeza.Dock = DockStyle.Top;
            lvLimpeza.Height = 290;

            itensLimpeza = Limpeza.Itens();
            foreach (var i in itensLimpeza)
            {
                var it = new ListViewItem(new[] { i.Nome, "—", i.Descricao });
                it.Checked = i.Marcado;
                it.Tag = i;
                lvLimpeza.Items.Add(it);
            }

            txtLog = new TextBox();
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.Dock = DockStyle.Fill;
            txtLog.Font = new Font("Consolas", 9f);
            txtLog.Text = L.T("Marque o que quer limpar e clique em \"Limpar selecionados\". Itens desmarcados por padrão têm efeitos que vale ler antes.",
                              "Check what you want to clean and click \"Clean selected\". Items unchecked by default have side effects worth reading first.");

            btnMedir.Click += (s, e) => MedirLimpeza();
            btnLimpar.Click += (s, e) => ExecutarLimpeza();

            var split = new Panel();
            split.Dock = DockStyle.Top;
            split.Height = 6;

            tp.Controls.Add(txtLog);
            tp.Controls.Add(split);
            tp.Controls.Add(lvLimpeza);
            tp.Controls.Add(barra);
            tp.Enter += (s, e) => { if (itensLimpeza.All(i => i.Estimado == -2)) MedirLimpeza(); };
            return tp;
        }

        void Log(string s)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), s); return; }
            txtLog.AppendText(Environment.NewLine + s);
        }

        void MedirLimpeza()
        {
            btnMedir.Enabled = btnLimpar.Enabled = false;
            foreach (ListViewItem it in lvLimpeza.Items) it.SubItems[1].Text = L.T("calculando...", "calculating...");
            var itens = itensLimpeza.ToList();
            Task.Factory.StartNew(() =>
            {
                foreach (var i in itens)
                {
                    long v;
                    try { v = i.Medir(); } catch { v = -1; }
                    i.Estimado = v;
                    var item = i;
                    BeginInvoke(new Action(() =>
                    {
                        foreach (ListViewItem it in lvLimpeza.Items)
                            if (it.Tag == item) it.SubItems[1].Text = item.Estimado >= 0 ? Util.Tam(item.Estimado) : L.T("não estimável", "can't estimate");
                    }));
                }
            }).ContinueWith(t =>
            {
                btnMedir.Enabled = btnLimpar.Enabled = true;
                long total = itensLimpeza.Where(i => i.Estimado > 0).Sum(i => i.Estimado);
                Log(L.T("Total que pode ser liberado (itens estimáveis): ", "Total that can be freed (estimable items): ") + Util.Tam(total));
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void ExecutarLimpeza()
        {
            var marcados = lvLimpeza.Items.Cast<ListViewItem>().Where(x => x.Checked).Select(x => (ItemLimpeza)x.Tag).ToList();
            if (marcados.Count == 0) { MessageBox.Show(L.T("Marque pelo menos um item.", "Check at least one item."), Text); return; }
            if (MessageBox.Show(L.T("Limpar ", "Clean ") + marcados.Count + L.T(" item(ns)?", " item(s)?") + "\n\n" + string.Join("\n", marcados.Select(m => "• " + m.Nome)),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            btnMedir.Enabled = btnLimpar.Enabled = false;
            long livreAntes = LivreAgora();
            txtLog.Text = L.T("Iniciando limpeza...", "Starting cleanup...");
            Task.Factory.StartNew(() =>
            {
                foreach (var m in marcados)
                {
                    Log("• " + m.Nome + "...");
                    long antes = LivreAgora();
                    try { m.Executar(Log); } catch (Exception ex) { Log(L.T("   erro: ", "   error: ") + ex.Message); }
                    Log(L.T("   liberado: ", "   freed: ") + Util.Tam(Math.Max(0, LivreAgora() - antes)));
                }
            }).ContinueWith(t =>
            {
                btnMedir.Enabled = btnLimpar.Enabled = true;
                AtualizaDisco();
                Log("");
                Log(L.T("Concluído. Total liberado: ", "Done. Total freed: ") + Util.Tam(Math.Max(0, LivreAgora() - livreAntes)));
                MedirLimpeza();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }
}
