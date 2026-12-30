using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using BBModAPI;
using BBSetup;
using Microsoft.Win32;

class ModManagerForm : Form {
    readonly Color bg = Color.FromArgb(26, 23, 27);
    readonly Color card = Color.FromArgb(40, 36, 42);
    readonly Color gold = Color.FromArgb(245, 193, 101);
    readonly Color paper = Color.FromArgb(245, 237, 221);
    readonly Color muted = Color.FromArgb(170, 162, 152);
    readonly Color danger = Color.FromArgb(230, 96, 86);

    TextBox pathBox;
    Label statusLabel, feedbackLabel;
    CheckedListBox modList;
    Label detailTitle, detailMeta, detailDesc;
    Button btnInstall, btnRemove, btnSave, btnUp, btnDown, btnOpenMods, btnOpenLog, btnLaunch;

    readonly List<ModManifest> items = new List<ModManifest>();
    bool updatingList;

    [STAThread]
    static void Main(string[] args) {
        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string initial = args.Length > 0 ? args[0] : FindGame();
        Application.Run(new ModManagerForm(initial));
    }

    static IEnumerable<string> Locations() {
        yield return Environment.CurrentDirectory;
        yield return Path.GetFullPath("..");
        string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        foreach (string home in new[] { steam, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam") }) {
            if (string.IsNullOrEmpty(home)) continue;
            yield return Path.Combine(home, @"steamapps\common\Bastard Bonds");
            string vdf = Path.Combine(home, @"steamapps\libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (string l in File.ReadLines(vdf)) {
                var m = Regex.Match(l, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                if (m.Success) yield return Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\common\Bastard Bonds");
            }
        }
    }

    static string FindGame() {
        try { return Locations().FirstOrDefault(p => File.Exists(Path.Combine(p, "BB.exe"))) ?? ""; }
        catch { return ""; }
    }

    Label MakeLabel(string text, int x, int y, int w, int h, float size, Color color, bool bold) {
        var l = new Label {
            Text = text, ForeColor = color, UseMnemonic = false,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
        };
        l.SetBounds(x, y, w, h);
        Controls.Add(l);
        return l;
    }

    Button MakeBtn(string text, int x, int y, int w, int h, bool accent, EventHandler onClick) {
        var b = new Button {
            Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = accent ? gold : Color.FromArgb(56, 51, 58),
            ForeColor = accent ? bg : paper,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
        };
        b.FlatAppearance.BorderSize = 0;
        b.SetBounds(x, y, w, h);
        b.Click += onClick;
        Controls.Add(b);
        return b;
    }

    ModManagerForm(string initialDir) {
        Text = "Bastard Bonds ModLoader  •  v" + Patcher.Version;
        BackColor = bg;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(780, 560);

        MakeLabel("BASTARD BONDS   /   MOD LOADER   •   v" + Patcher.Version, 26, 18, 720, 22, 9.5f, gold, true);
        MakeLabel("Менеджер модов", 24, 38, 420, 38, 22, paper, true);
        statusLabel = MakeLabel("", 440, 46, 314, 24, 10, gold, true);
        statusLabel.TextAlign = ContentAlignment.MiddleRight;

        MakeLabel("Папка игры (BB.exe)", 26, 86, 260, 20, 9, muted, true);
        pathBox = new TextBox {
            Font = new Font("Segoe UI", 10), BackColor = card, ForeColor = paper,
            BorderStyle = BorderStyle.FixedSingle
        };
        pathBox.SetBounds(26, 108, 608, 28);
        Controls.Add(pathBox);
        MakeBtn("Выбрать…", 644, 106, 110, 30, false, delegate {
            using (var fd = new OpenFileDialog { Title = "Выберите BB.exe", Filter = "Bastard Bonds|BB.exe", FileName = "BB.exe" }) {
                if (fd.ShowDialog() == DialogResult.OK) pathBox.Text = Path.GetDirectoryName(fd.FileName);
            }
        });

        btnInstall = MakeBtn("Установить / Обновить лоадер", 26, 146, 260, 36, true, delegate { RunInstall(); });
        btnRemove = MakeBtn("Удалить лоадер (оригинал)", 296, 146, 210, 36, false, delegate { RunRemove(); });
        btnLaunch = MakeBtn("Запустить игру", 594, 146, 160, 36, false, delegate { LaunchGame(); });

        MakeLabel("Моды (порядок сверху вниз, галочка — включить)", 26, 198, 430, 20, 9, muted, true);
        modList = new CheckedListBox {
            BackColor = card, ForeColor = paper, BorderStyle = BorderStyle.FixedSingle,
            CheckOnClick = true, Font = new Font("Segoe UI", 10), IntegralHeight = false
        };
        modList.SetBounds(26, 220, 410, 220);
        modList.SelectedIndexChanged += delegate { UpdateDetail(); };
        modList.ItemCheck += delegate { if (!updatingList) feedbackLabel.Text = "Есть несохранённые изменения — нажмите «Сохранить порядок и выбор»."; };
        Controls.Add(modList);

        btnUp = MakeBtn("↑", 444, 220, 36, 36, false, delegate { MoveSelected(-1); });
        btnDown = MakeBtn("↓", 444, 262, 36, 36, false, delegate { MoveSelected(1); });

        var detailPanel = new Panel { BackColor = card };
        detailPanel.SetBounds(490, 220, 264, 220);
        Controls.Add(detailPanel);
        detailTitle = new Label { ForeColor = paper, Font = new Font("Segoe UI", 11.5f, FontStyle.Bold), UseMnemonic = false };
        detailTitle.SetBounds(14, 12, 236, 46);
        detailMeta = new Label { ForeColor = gold, Font = new Font("Segoe UI", 9, FontStyle.Regular), UseMnemonic = false };
        detailMeta.SetBounds(14, 62, 236, 40);
        detailDesc = new Label { ForeColor = muted, Font = new Font("Segoe UI", 9.5f, FontStyle.Regular), UseMnemonic = false };
        detailDesc.SetBounds(14, 106, 236, 102);
        detailPanel.Controls.AddRange(new Control[] { detailTitle, detailMeta, detailDesc });

        btnSave = MakeBtn("Сохранить порядок и выбор", 26, 456, 260, 38, true, delegate { SaveMods(); });
        btnOpenMods = MakeBtn("Открыть Mods/", 296, 456, 140, 38, false, delegate { OpenFolder(ModsDir); });
        btnOpenLog = MakeBtn("Открыть лог", 446, 456, 130, 38, false, delegate { OpenLog(); });
        MakeBtn("Обновить список", 586, 456, 168, 38, false, delegate { RefreshAll(); });

        feedbackLabel = MakeLabel("Готово.", 26, 510, 728, 34, 9.5f, paper, false);

        pathBox.TextChanged += delegate { RefreshAll(); };
        pathBox.Text = initialDir;
        RefreshAll();
    }

    string GameDir { get { return pathBox.Text.Trim(); } }
    string ModsDir { get { return string.IsNullOrEmpty(GameDir) ? "" : Path.Combine(GameDir, "Mods"); } }

    void RefreshAll() {
        LoaderState st = Patcher.DetectState(GameDir);
        switch (st) {
            case LoaderState.InvalidDir: statusLabel.Text = "Папка не выбрана"; statusLabel.ForeColor = muted; break;
            case LoaderState.Clean: statusLabel.Text = "Оригинал 1.2.9 (лоадер не установлен)"; statusLabel.ForeColor = muted; break;
            case LoaderState.Installed: statusLabel.Text = "● Лоадер установлен"; statusLabel.ForeColor = gold; break;
            case LoaderState.LegacyRuInstalled: statusLabel.Text = "● Найден BastardBonds-RU v1.0.x (миграция)"; statusLabel.ForeColor = gold; break;
            case LoaderState.ModifiedUnknown: statusLabel.Text = "⚠ Изменённый Assembly-CSharp.dll"; statusLabel.ForeColor = danger; break;
        }
        bool valid = st != LoaderState.InvalidDir;
        btnInstall.Enabled = valid && st != LoaderState.ModifiedUnknown;
        btnInstall.Text = st == LoaderState.LegacyRuInstalled ? "Мигрировать на ModLoader" :
            (st == LoaderState.Installed ? "Обновить лоадер" : "Установить лоадер");
        btnRemove.Enabled = st == LoaderState.Installed;
        btnLaunch.Enabled = valid;
        btnOpenMods.Enabled = valid;
        btnOpenLog.Enabled = valid;
        btnSave.Enabled = valid;

        LoadModList();
    }

    void LoadModList() {
        updatingList = true;
        items.Clear();
        modList.Items.Clear();
        try {
            string modsDir = ModsDir;
            var discovered = new List<ModManifest>();
            var enabled = new List<string>();
            var badJson = new List<string>();
            if (!string.IsNullOrEmpty(modsDir) && Directory.Exists(modsDir)) {
                foreach (string d in Directory.GetDirectories(modsDir)) {
                    if (!File.Exists(Path.Combine(d, "mod.json"))) continue;
                    try { discovered.Add(ModManifest.Load(d)); }
                    catch (Exception e) { badJson.Add(Path.GetFileName(d) + ": " + e.Message); }
                }
                string listFile = Path.Combine(modsDir, "mods.txt");
                if (File.Exists(listFile)) {
                    enabled = File.ReadAllLines(listFile, Encoding.UTF8)
                        .Select(x => x.Trim()).Where(x => x.Length > 0 && x[0] != '#' && x[0] != ';').ToList();
                } else {
                    enabled = discovered.Select(x => x.Id).ToList();
                }
            }
            // Add enabled in saved order, then disabled alphabetically
            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in enabled) {
                var m = discovered.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                if (m != null && added.Add(m.Id)) {
                    items.Add(m);
                    modList.Items.Add(FormatRow(m), true);
                }
            }
            foreach (var m in discovered.OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase)) {
                if (added.Add(m.Id)) {
                    items.Add(m);
                    modList.Items.Add(FormatRow(m), false);
                }
            }
            if (modList.Items.Count > 0) modList.SelectedIndex = 0;
            if (badJson.Count > 0)
                feedbackLabel.Text = "Ошибка mod.json: " + string.Join(" | ", badJson.ToArray());
        } finally { updatingList = false; }
        UpdateDetail();
    }

    static string FormatRow(ModManifest m) {
        return m.Name + "  (v" + m.Version + ")" + (string.IsNullOrEmpty(m.Patcher) ? "" : " [patch]");
    }

    void UpdateDetail() {
        int idx = modList.SelectedIndex;
        if (idx < 0 || idx >= items.Count) {
            detailTitle.Text = "Нет выбранного мода";
            detailMeta.Text = "Скопируйте папку мода в Mods/ и нажмите «Обновить список».";
            detailDesc.Text = "";
            return;
        }
        var m = items[idx];
        detailTitle.Text = m.Name;
        detailMeta.Text = "ID: " + m.Id + "   v" + m.Version +
            (string.IsNullOrEmpty(m.Author) ? "" : "\nАвтор: " + m.Author) +
            (m.Requires.Count > 0 ? "\nТребует: " + string.Join(", ", m.Requires.ToArray()) : "");
        detailDesc.Text = string.IsNullOrEmpty(m.Description) ? "Описание не указано." : m.Description;
    }

    void MoveSelected(int delta) {
        int i = modList.SelectedIndex;
        int j = i + delta;
        if (i < 0 || j < 0 || j >= items.Count) return;
        updatingList = true;
        try {
            var m = items[i];
            bool chk = modList.GetItemChecked(i);
            items.RemoveAt(i);
            items.Insert(j, m);
            modList.Items.RemoveAt(i);
            modList.Items.Insert(j, FormatRow(m));
            modList.SetItemChecked(j, chk);
            modList.SelectedIndex = j;
            feedbackLabel.Text = "Порядок изменён — нажмите «Сохранить порядок и выбор».";
        } finally { updatingList = false; }
    }

    void SaveMods() {
        try {
            if (!Directory.Exists(ModsDir)) Directory.CreateDirectory(ModsDir);
            string listFile = Path.Combine(ModsDir, "mods.txt");
            var prevIds = File.Exists(listFile)
                ? File.ReadAllLines(listFile, Encoding.UTF8).Select(x => x.Trim()).Where(x => x.Length > 0).ToList()
                : new List<string>();
            bool hadPatcher = items.Any(m => !string.IsNullOrEmpty(m.Patcher) && prevIds.Any(id => string.Equals(id, m.Id, StringComparison.OrdinalIgnoreCase)));
            var enabled = new List<string>();
            bool hasPatcher = false;
            for (int i = 0; i < items.Count; i++) {
                if (modList.GetItemChecked(i)) {
                    enabled.Add(items[i].Id);
                    if (!string.IsNullOrEmpty(items[i].Patcher)) hasPatcher = true;
                }
            }
            File.WriteAllLines(listFile, enabled.ToArray(), Encoding.UTF8);
            if ((hasPatcher || hadPatcher) && Patcher.DetectState(GameDir) == LoaderState.Installed) {
                string msg = Patcher.Install(GameDir, AppDomain.CurrentDomain.BaseDirectory, false);
                feedbackLabel.Text = "Сохранено (" + enabled.Count + " вкл.). " + msg;
            } else {
                feedbackLabel.Text = "Сохранено! Включено модов: " + enabled.Count + ". В игре нажмите F10 для проверки.";
            }
        } catch (Exception e) {
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void RunInstall() {
        try {
            UseWaitCursor = true;
            feedbackLabel.Text = "Устанавливаем загрузчик…";
            feedbackLabel.Refresh();
            string res = Patcher.Install(GameDir, AppDomain.CurrentDomain.BaseDirectory, true);
            RefreshAll();
            feedbackLabel.Text = res + " Можно запускать игру!";
        } catch (Exception e) {
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            RefreshAll();
        } finally { UseWaitCursor = false; }
    }

    void RunRemove() {
        if (MessageBox.Show(this, "Восстановить оригинальный Assembly-CSharp.dll и отключить лоадер?\nПапка Mods/ с вашими модами и настройками останется.",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try {
            UseWaitCursor = true;
            string res = Patcher.Remove(GameDir);
            RefreshAll();
            feedbackLabel.Text = res;
        } catch (Exception e) {
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        } finally { UseWaitCursor = false; }
    }

    void OpenFolder(string dir) {
        if (string.IsNullOrEmpty(dir)) return;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        Process.Start("explorer.exe", dir);
    }

    void OpenLog() {
        string log = Path.Combine(ModsDir, "modloader.log");
        if (!File.Exists(log)) {
            MessageBox.Show(this, "Лог ещё не создан. Запустите игру хотя бы один раз с установленным лоадером.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Process.Start("notepad.exe", log);
    }

    void LaunchGame() {
        string exe = Path.Combine(GameDir, "BB.exe");
        if (!File.Exists(exe)) return;
        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = GameDir });
    }
}
