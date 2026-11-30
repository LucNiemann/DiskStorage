// DiskStorage v1.0 — mostra o que ocupa espaço no disco e ajuda a liberar.
// Compatível com o compilador C# 5 que já vem no Windows (.NET Framework 4.x).

using System;
using System.Collections.Generic;
using System.Diagnostics;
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
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace DiskStorage
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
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
                    MessageBox.Show("O DiskStorage precisa ser aberto como administrador.", "DiskStorage",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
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
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return "(tempo esgotado)"; }
                    return (outTask.Result + errTask.Result).Trim();
                }
            }
            catch (Exception ex) { return "erro: " + ex.Message; }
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
                                p.Data = d.Length == 8 ? d.Substring(6, 2) + "/" + d.Substring(4, 2) + "/" + d.Substring(0, 4) : d;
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
            if (erros > 0) log("   " + erros + " item(ns) em uso foram ignorados (normal).");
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
            it.Nome = "Arquivos temporários dos usuários";
            it.Descricao = "Pasta Temp de cada usuário do PC. Itens em uso são pulados.";
            it.Marcado = true;
            it.Medir = () => Soma(PastasPorUsuario(@"AppData\Local\Temp"));
            it.Executar = log => LimparPastas(PastasPorUsuario(@"AppData\Local\Temp"), log);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = "Temporários do Windows";
            it.Descricao = @"Pasta Windows\Temp.";
            it.Marcado = true;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(Win, "Temp"));
            it.Executar = log => LimparPastas(new[] { Path.Combine(Win, "Temp") }, log);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = "Cache do Windows Update";
            it.Descricao = "Atualizações já baixadas/instaladas. O Windows baixa de novo se precisar.";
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
            it.Nome = "Cache de Otimização de Entrega";
            it.Descricao = "Pedaços de atualizações compartilhados entre PCs.";
            it.Marcado = true;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"));
            it.Executar = log =>
            {
                string r = Util.Rodar("powershell.exe", "-NoProfile -Command \"Delete-DeliveryOptimizationCache -Force\"", 300000);
                if (r.Length > 0) log("   " + r);
            };
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = "Relatórios de erro do Windows";
            it.Descricao = "Relatórios de travamentos já enviados ou antigos.";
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
            it.Nome = "Despejos de memória (dumps)";
            it.Descricao = "Arquivos gerados em telas azuis e travamentos de programas.";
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
            it.Nome = "Lixeira";
            it.Descricao = "Esvazia a lixeira de todos os discos.";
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
            it.Nome = "Cache dos navegadores";
            it.Descricao = "Chrome, Edge, Brave, Epic, Opera e Firefox. Feche os navegadores antes. Não apaga senhas, favoritos nem histórico.";
            it.Marcado = false;
            it.Medir = () => Soma(CachesNavegadores());
            it.Executar = log => LimparPastas(CachesNavegadores(), log);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = "Desligar hibernação (hiberfil.sys)";
            it.Descricao = "Apaga o arquivo de hibernação. O PC deixa de hibernar e de usar a \"inicialização rápida\".";
            it.Marcado = false;
            it.Medir = () => Util.TamanhoArquivo(Path.Combine(Raiz, "hiberfil.sys"));
            it.Executar = log => Util.Rodar("powercfg.exe", "/h off", 60000);
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = "Restos de atualização do Windows";
            it.Descricao = "Windows.old e pastas $WINDOWS.~BT / $Windows.~WS. Depois disso não dá para voltar à versão anterior do Windows.";
            it.Marcado = false;
            it.Medir = () => Util.TamanhoPasta(Path.Combine(Raiz, "Windows.old")) + Util.TamanhoPasta(Path.Combine(Raiz, "$WINDOWS.~BT"))
                             + Util.TamanhoPasta(Path.Combine(Raiz, "$Windows.~WS"));
            it.Executar = log =>
            {
                foreach (var nome in new[] { "Windows.old", "$WINDOWS.~BT", "$Windows.~WS" })
                {
                    string p = Path.Combine(Raiz, nome);
                    if (!Directory.Exists(p)) continue;
                    log("   Tomando posse de " + p + " (pode demorar)...");
                    Util.Rodar("takeown.exe", "/F \"" + p + "\" /R /A /D S", 1800000);
                    Util.Rodar("takeown.exe", "/F \"" + p + "\" /R /A /D Y", 1800000);
                    Util.Rodar("icacls.exe", "\"" + p + "\" /grant *S-1-5-32-544:F /T /C /Q", 1800000);
                    int erros = 0;
                    Util.ApagarPasta(p, ref erros);
                    Util.Rodar("cmd.exe", "/c rd /s /q \"" + p + "\"", 1800000);
                    if (Directory.Exists(p)) log("   Não foi possível apagar tudo de " + p);
                }
            };
            lista.Add(it);

            it = new ItemLimpeza();
            it.Nome = "Limpeza de componentes do Windows (WinSxS)";
            it.Descricao = "Remove versões antigas de componentes deixadas por atualizações (DISM). Pode levar de 5 a 30 minutos.";
            it.Marcado = false;
            it.Medir = () => -1;
            it.Executar = log =>
            {
                log("   Rodando DISM, aguarde...");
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

        const string NOTA = "Obs.: a pasta Windows pode parecer maior do que realmente ocupa, porque o Windows reaproveita arquivos (WinSxS).";

        public MainForm()
        {
            Text = "DiskStorage v1.0";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Font = new Font("Segoe UI", 9f);
            Size = new Size(1000, 680);
            MinimumSize = new Size(800, 520);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;

            // ---- topo: disco
            var topo = new TableLayoutPanel();
            topo.Dock = DockStyle.Top;
            topo.Height = 64;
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
            btnAtualizar.Text = "Atualizar";
            btnAtualizar.Dock = DockStyle.Fill;
            btnAtualizar.Click += (s, e) => AtualizaDisco();

            lblDisco = new Label();
            lblDisco.Dock = DockStyle.Fill;
            lblDisco.TextAlign = ContentAlignment.MiddleLeft;

            topo.Controls.Add(cbDisco, 0, 0);
            topo.Controls.Add(barDisco, 1, 0);
            topo.Controls.Add(btnAtualizar, 2, 0);
            topo.Controls.Add(lblDisco, 1, 1);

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
                    lblStatus.Text = "Analisando... " + scanner.Arquivos.ToString("N0") + " arquivos — " + Encurta(scanner.Atual, 90);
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
                lblDisco.Text = "Usado " + Util.Tam(usado) + " de " + Util.Tam(d.TotalSize) + "  —  Livre: " + Util.Tam(d.TotalFreeSpace)
                                + (d.TotalFreeSpace < d.TotalSize / 20 ? "   ⚠ pouco espaço livre" : "");
                lblDisco.ForeColor = d.TotalFreeSpace < d.TotalSize / 20 ? Color.Firebrick : SystemColors.ControlText;
            }
            catch (Exception ex) { lblDisco.Text = "Erro ao ler o disco: " + ex.Message; }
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
            var tp = new TabPage("Pastas");
            var barra = Barra();
            btnAnalisar = Botao("Analisar disco", 120);
            btnVoltar = Botao("◀ Voltar", 80);
            btnExplorer = Botao("Abrir no Explorer", 120);
            btnApagarPasta = Botao("Apagar pasta selecionada", 160);
            btnVoltar.Enabled = btnExplorer.Enabled = btnApagarPasta.Enabled = false;
            barra.Controls.AddRange(new Control[] { btnAnalisar, btnVoltar, btnExplorer, btnApagarPasta });

            lblCaminho = new Label();
            lblCaminho.Dock = DockStyle.Top;
            lblCaminho.Height = 24;
            lblCaminho.Padding = new Padding(6, 4, 0, 0);
            lblCaminho.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblCaminho.Text = "Clique em \"Analisar disco\". Depois, dê dois cliques numa pasta para entrar nela.";

            lvPastas = Lista("Pasta", 420, "Tamanho", 100, "% da pasta atual", 120, "Arquivos", 100);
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
            btnAnalisar.Text = "Parar";
            btnVoltar.Enabled = btnExplorer.Enabled = btnApagarPasta.Enabled = false;
            lvPastas.Items.Clear();
            timer.Start();
            Task.Factory.StartNew(() => sc.Analisar(disco)).ContinueWith(t =>
            {
                timer.Stop();
                scanner = null;
                btnAnalisar.Text = "Analisar disco";
                if (t.IsFaulted)
                {
                    lblStatus.Text = "Erro na análise: " + t.Exception.GetBaseException().Message;
                    return;
                }
                raiz = t.Result;
                Mostra(raiz);
                PreencheArquivos(sc.Maiores);
                lblStatus.Text = (sc.Cancelar ? "Análise interrompida (resultado parcial): " : "Análise concluída: ")
                                 + sc.Arquivos.ToString("N0") + " arquivos, " + Util.Tam(raiz.Size) + ".  " + NOTA;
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
                var it = new ListViewItem(new[] { "(arquivos soltos nesta pasta)", Util.Tam(soltos),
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
                    motivo = "Esta é uma pasta essencial do sistema e não pode ser apagada inteira. Entre nela e apague só o que não precisa.";
                    return true;
                }
            if (p.Equals(win, StringComparison.OrdinalIgnoreCase) || p.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase))
            {
                motivo = "Pastas dentro do Windows não podem ser apagadas por aqui. Use a aba \"Limpeza rápida\", que limpa as partes seguras do Windows.";
                return true;
            }
            return false;
        }

        void ApagarSelecionada()
        {
            var n = Selecionada();
            if (n == null) { MessageBox.Show("Selecione uma pasta da lista.", Text); return; }
            string motivo;
            if (Protegida(n.Path, out motivo)) { MessageBox.Show(motivo, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

            string aviso = "Apagar DEFINITIVAMENTE esta pasta?\n\n" + n.Path + "\n\nTamanho: " + Util.Tam(n.Size) +
                           "\n\nNão vai para a lixeira. Não tem como desfazer.";
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (n.Path.StartsWith(pf, StringComparison.OrdinalIgnoreCase) || n.Path.StartsWith(pf86, StringComparison.OrdinalIgnoreCase))
                aviso += "\n\nATENÇÃO: isto é pasta de programa. O ideal é desinstalar pela aba \"Programas\". Apague daqui só restos de programas já desinstalados.";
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
                MessageBox.Show("Espaço liberado: " + Util.Tam(Math.Max(0, liberado)) +
                    (erros > 0 ? "\n\n" + erros + " item(ns) não puderam ser apagados (em uso ou sem permissão). Feche o programa que usa a pasta e tente de novo." : ""),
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
            var tp = new TabPage("Maiores arquivos");
            var barra = Barra();
            btnAbrirArq = Botao("Mostrar no Explorer", 130);
            btnApagarArq = Botao("Apagar arquivo(s) selecionado(s)", 200);
            barra.Controls.AddRange(new Control[] { btnAbrirArq, btnApagarArq });
            var info = new Label();
            info.Text = "Os 200 maiores arquivos encontrados na análise (aba Pastas → Analisar disco).";
            info.AutoSize = true;
            info.Padding = new Padding(8, 7, 0, 0);
            barra.Controls.Add(info);

            lvArquivos = Lista("Arquivo", 300, "Tamanho", 90, "Pasta", 520);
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
            if (lvArquivos.SelectedItems.Count == 0) { MessageBox.Show("Selecione um ou mais arquivos.", Text); return; }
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
                    MessageBox.Show("Não é seguro apagar arquivos do sistema por aqui:\n" + f.Path +
                        "\n\nPara o hiberfil.sys, use a aba \"Limpeza rápida\" → Desligar hibernação.", Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                arquivos.Add(f);
            }
            long total = arquivos.Sum(x => x.Size);
            if (MessageBox.Show("Apagar DEFINITIVAMENTE " + arquivos.Count + " arquivo(s), total " + Util.Tam(total) + "?\n\nNão vai para a lixeira.",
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
            MessageBox.Show("Espaço liberado: " + Util.Tam(Math.Max(0, LivreAgora() - livreAntes)) +
                (erros > 0 ? "\n" + erros + " arquivo(s) não puderam ser apagados (em uso)." : "") +
                "\n\nRode \"Analisar disco\" de novo para atualizar a aba Pastas.", Text);
        }

        // ============================================================ aba Programas

        TabPage CriaAbaProgramas()
        {
            var tp = new TabPage("Programas");
            var barra = Barra();
            btnCarregarProg = Botao("Carregar lista", 110);
            btnDesinstalar = Botao("Desinstalar selecionado", 160);
            lblProg = new Label();
            lblProg.AutoSize = true;
            lblProg.Padding = new Padding(8, 7, 0, 0);
            barra.Controls.AddRange(new Control[] { btnCarregarProg, btnDesinstalar, lblProg });

            lvProgramas = Lista("Programa", 360, "Tamanho", 90, "Editor", 220, "Instalado em", 100, "Versão", 120);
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
            lblProg.Text = "Lendo programas instalados...";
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
                if (t.IsFaulted) { lblProg.Text = "Erro ao ler a lista."; return; }
                programas = t.Result;
                ordemColuna = 1; ordemDesc = true;
                PreencheProgramas();
                lblProg.Text = programas.Count + " programas. Clique no título da coluna para ordenar. Tamanho \"?\" = o programa não informa.";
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
                case 3:
                    Func<Programa, string> chave = p => p.Data.Length == 10 ? p.Data.Substring(6) + p.Data.Substring(3, 2) + p.Data.Substring(0, 2) : "";
                    q = ordemDesc ? programas.OrderByDescending(chave) : programas.OrderBy(chave); break;
                case 4: q = ordemDesc ? programas.OrderByDescending(p => p.Versao) : programas.OrderBy(p => p.Versao); break;
                default: q = ordemDesc ? programas.OrderByDescending(p => p.Nome) : programas.OrderBy(p => p.Nome); break;
            }
            lvProgramas.BeginUpdate();
            lvProgramas.Items.Clear();
            foreach (var p in q)
            {
                var it = new ListViewItem(new[] { p.Nome, p.Tamanho >= 0 ? Util.Tam(p.Tamanho) : "?", p.Editor, p.Data, p.Versao });
                it.Tag = p;
                if (p.Tamanho >= 1024L * 1024 * 1024) it.ForeColor = Color.Firebrick;
                lvProgramas.Items.Add(it);
            }
            lvProgramas.EndUpdate();
        }

        void DesinstalarSelecionado()
        {
            if (lvProgramas.SelectedItems.Count == 0) { MessageBox.Show("Selecione um programa da lista.", Text); return; }
            var p = (Programa)lvProgramas.SelectedItems[0].Tag;
            if (MessageBox.Show("Abrir o desinstalador de:\n\n" + p.Nome + "\n\nSiga as telas do desinstalador. Quando terminar, clique em \"Carregar lista\" para atualizar.",
                    Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { Programas.Desinstalar(p); }
            catch (Exception ex) { MessageBox.Show("Não foi possível abrir o desinstalador: " + ex.Message, Text); }
        }

        // ============================================================ aba Limpeza rápida

        TabPage CriaAbaLimpeza()
        {
            var tp = new TabPage("Limpeza rápida");
            var barra = Barra();
            btnMedir = Botao("Calcular espaço", 120);
            btnLimpar = Botao("Limpar selecionados", 150);
            barra.Controls.AddRange(new Control[] { btnMedir, btnLimpar });

            lvLimpeza = Lista("Item", 300, "Espaço", 90, "O que é", 560);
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
            txtLog.Text = "Marque o que quer limpar e clique em \"Limpar selecionados\". Itens desmarcados por padrão têm efeitos que vale ler antes.";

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
            foreach (ListViewItem it in lvLimpeza.Items) it.SubItems[1].Text = "calculando...";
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
                            if (it.Tag == item) it.SubItems[1].Text = item.Estimado >= 0 ? Util.Tam(item.Estimado) : "não estimável";
                    }));
                }
            }).ContinueWith(t =>
            {
                btnMedir.Enabled = btnLimpar.Enabled = true;
                long total = itensLimpeza.Where(i => i.Estimado > 0).Sum(i => i.Estimado);
                Log("Total que pode ser liberado (itens estimáveis): " + Util.Tam(total));
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        void ExecutarLimpeza()
        {
            var marcados = lvLimpeza.Items.Cast<ListViewItem>().Where(x => x.Checked).Select(x => (ItemLimpeza)x.Tag).ToList();
            if (marcados.Count == 0) { MessageBox.Show("Marque pelo menos um item.", Text); return; }
            if (MessageBox.Show("Limpar " + marcados.Count + " item(ns)?\n\n" + string.Join("\n", marcados.Select(m => "• " + m.Nome)),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            btnMedir.Enabled = btnLimpar.Enabled = false;
            long livreAntes = LivreAgora();
            txtLog.Text = "Iniciando limpeza...";
            Task.Factory.StartNew(() =>
            {
                foreach (var m in marcados)
                {
                    Log("• " + m.Nome + "...");
                    long antes = LivreAgora();
                    try { m.Executar(Log); } catch (Exception ex) { Log("   erro: " + ex.Message); }
                    Log("   liberado: " + Util.Tam(Math.Max(0, LivreAgora() - antes)));
                }
            }).ContinueWith(t =>
            {
                btnMedir.Enabled = btnLimpar.Enabled = true;
                AtualizaDisco();
                Log("");
                Log("Concluído. Total liberado: " + Util.Tam(Math.Max(0, LivreAgora() - livreAntes)));
                MedirLimpeza();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }
}
