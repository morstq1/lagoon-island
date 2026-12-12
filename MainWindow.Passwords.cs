using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lagoon.Services;
using Microsoft.Win32;

namespace Lagoon;

/// <summary>
/// Password manager tab. The vault itself (Services/PasswordVault.cs) is a
/// local encrypted file guarded by a master password; this file is only the
/// island UI around it. Passwords are never logged, never put in settings,
/// and a copied password is wiped from the clipboard after 30 seconds.
/// </summary>
public partial class MainWindow
{
    private readonly PasswordVault _vault = new();
    private string _vaultSearch = "";
    private string? _editingId;
    private bool _vaultFormOpen;
    private readonly HashSet<string> _shownPasswords = [];
    private DateTime _vaultActivity = DateTime.Now;
    private DispatcherTimer? _vaultLockTimer;
    private DispatcherTimer? _clipboardWipeTimer;
    private string? _copiedSecret;
    private string? _pendingImportPath;

    private Style VaultStyle(string name) => (Style)FindResource(name);

    private void TouchVault() => _vaultActivity = DateTime.Now;

    private void EnsureVaultTimers()
    {
        if (_vaultLockTimer != null) return;
        _vaultLockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _vaultLockTimer.Tick += (_, _) =>
        {
            int minutes = _settings.VaultAutoLockMinutes;
            if (_vault.IsUnlocked && minutes > 0 &&
                DateTime.Now - _vaultActivity > TimeSpan.FromMinutes(minutes))
                LockVault();
        };
        _vaultLockTimer.Start();
    }

    private void LockVault()
    {
        _vault.Lock();
        _shownPasswords.Clear();
        _editingId = null;
        _vaultFormOpen = false;
        _pendingImportPath = null;
        if (TabPasswords.IsChecked == true) RenderPasswords();
    }

    private TextBlock VaultCaption(string text) =>
        new() { Text = text, Style = VaultStyle("Caption") };

    private TextBlock VaultMuted(string text, double size = 11.5) =>
        new() { Text = text, Style = VaultStyle("Muted"), FontSize = size, TextWrapping = TextWrapping.Wrap };

    private Button VaultButton(string content, string style = "ToolChip", string? tip = null)
    {
        var b = new Button
        {
            Content = content, Style = VaultStyle(style), Padding = new Thickness(12, 5, 12, 5),
            ToolTip = tip, VerticalAlignment = VerticalAlignment.Center,
        };
        b.Click += (_, _) => TouchVault();
        return b;
    }

    private Button VaultIcon(string glyph, string tip)
    {
        var b = new Button
        {
            Content = glyph, Style = VaultStyle("IconButton"), Width = 30, Height = 30,
            FontSize = 12.5, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center,
        };
        b.Click += (_, _) => TouchVault();
        return b;
    }

    private Border VaultTile(UIElement child, double top = 0) =>
        new() { Style = VaultStyle("Tile"), Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, top, 0, 0), Child = child };

    private void RenderPasswords()
    {
        EnsureVaultTimers();
        PasswordsRoot.Children.Clear();
        if (!_vault.Exists) RenderVaultCreate();
        else if (!_vault.IsUnlocked) RenderVaultUnlock();
        else RenderVaultEntries();
        Remeasure();
    }

    // ---------------------------------------------------------------- create / unlock

    private PasswordBox VaultMasterBox(string tip)
    {
        var box = new PasswordBox
        {
            Style = VaultStyle("SoftPasswordBox"), Height = 34, ToolTip = tip,
            Margin = new Thickness(0, 8, 0, 0),
        };
        return box;
    }

    private void RenderVaultCreate()
    {
        var panel = new StackPanel();
        panel.Children.Add(VaultCaption(L.T("МЕНЕДЖЕР ПАРОЛЕЙ")));
        panel.Children.Add(VaultMuted(L.T(
            "Пароли хранятся только на этом компьютере, в зашифрованном файле. " +
            "Придумайте мастер-пароль — им открывается хранилище."), 12));
        var first = VaultMasterBox(L.T("Мастер-пароль"));
        var second = VaultMasterBox(L.T("Мастер-пароль ещё раз"));
        var error = VaultMuted("", 11.5);
        var create = VaultButton(L.T("Создать хранилище"), "AccentPill");
        create.Margin = new Thickness(0, 10, 0, 0);
        create.HorizontalAlignment = HorizontalAlignment.Left;
        void TryCreate()
        {
            if (first.Password.Length < 8)
            { error.Text = L.T("Мастер-пароль должен быть не короче 8 символов."); return; }
            if (first.Password != second.Password)
            { error.Text = L.T("Пароли не совпадают."); return; }
            if (_vault.Create(first.Password))
            {
                TouchVault();
                RenderPasswords();
            }
            else error.Text = L.T("Не получилось создать хранилище.");
        }
        create.Click += (_, _) => TryCreate();
        second.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) TryCreate(); };
        panel.Children.Add(first);
        panel.Children.Add(second);
        panel.Children.Add(new TextBlock
        {
            Text = L.T("Запомните мастер-пароль: если забудете его, восстановить пароли будет нельзя — ни мы, ни кто-то ещё не сможем открыть хранилище."),
            Style = VaultStyle("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 0),
        });
        panel.Children.Add(error);
        panel.Children.Add(create);
        PasswordsRoot.Children.Add(VaultTile(panel));
    }

    private void RenderVaultUnlock()
    {
        var panel = new StackPanel();
        panel.Children.Add(VaultCaption(L.T("ХРАНИЛИЩЕ ЗАКРЫТО")));
        panel.Children.Add(VaultMuted(L.T("Введите мастер-пароль, чтобы открыть пароли."), 12));
        var box = VaultMasterBox(L.T("Мастер-пароль"));
        var error = VaultMuted("", 11.5);
        var open = VaultButton(L.T("Открыть"), "AccentPill");
        open.Margin = new Thickness(0, 10, 0, 0);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        void TryUnlock()
        {
            if (_vault.Unlock(box.Password))
            {
                TouchVault();
                RenderPasswords();
            }
            else
            {
                error.Text = L.T("Неверный мастер-пароль.");
                box.Clear();
                box.Focus();
            }
        }
        open.Click += (_, _) => TryUnlock();
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) TryUnlock(); };
        panel.Children.Add(box);
        panel.Children.Add(error);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(open);
        var import = VaultButton(L.T("Импорт хранилища…"), "GhostPill",
            L.T("Заменить хранилище зашифрованной копией"));
        import.Margin = new Thickness(8, 10, 0, 0);
        import.Click += (_, _) => PickVaultImport();
        row.Children.Add(import);
        panel.Children.Add(row);
        if (_pendingImportPath != null) panel.Children.Add(VaultImportPanel());
        PasswordsRoot.Children.Add(VaultTile(panel));
        box.Focus();
    }

    private UIElement VaultImportPanel()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(VaultMuted(L.T(
            "Введите мастер-пароль импортируемого хранилища. Текущее хранилище будет заменено."), 12));
        var box = VaultMasterBox(L.T("Мастер-пароль копии"));
        var error = VaultMuted("", 11.5);
        var go = VaultButton(L.T("Импортировать"), "AccentPill");
        go.Margin = new Thickness(0, 10, 0, 0);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        go.Click += (_, _) =>
        {
            if (_pendingImportPath != null && _vault.ImportEncrypted(_pendingImportPath, box.Password))
            {
                _pendingImportPath = null;
                TouchVault();
                ShowToast("\uE72E", L.T("Менеджер паролей"), L.T("Хранилище импортировано."));
                RenderPasswords();
            }
            else error.Text = L.T("Неверный мастер-пароль или файл повреждён. Ничего не изменено.");
        };
        panel.Children.Add(box);
        panel.Children.Add(error);
        panel.Children.Add(go);
        return panel;
    }

    private void PickVaultImport()
    {
        var dialog = new OpenFileDialog
        {
            Title = L.T("Импорт хранилища"),
            Filter = L.T("Хранилище Lagoon") + " (*.json)|*.json|" + L.T("Все файлы") + " (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == true)
        {
            _pendingImportPath = dialog.FileName;
            RenderPasswords();
        }
    }

    // ---------------------------------------------------------------- entries

    private void RenderVaultEntries()
    {
        // header: search + add + lock
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var search = new TextBox
        {
            Style = VaultStyle("SoftBox"), Height = 34, Text = _vaultSearch,
            ToolTip = L.T("Поиск по названию, логину и заметке"),
        };
        search.TextChanged += (_, _) =>
        {
            TouchVault();
            _vaultSearch = search.Text;
            RenderVaultList();
        };
        header.Children.Add(search);
        var add = VaultButton(L.T("Добавить"), "AccentPill");
        add.Margin = new Thickness(8, 0, 0, 0);
        add.Click += (_, _) =>
        {
            _editingId = null;
            _vaultFormOpen = true;
            RenderPasswords();
        };
        Grid.SetColumn(add, 1);
        header.Children.Add(add);
        var lockBtn = VaultIcon("\uE72E", L.T("Заблокировать"));
        lockBtn.Margin = new Thickness(4, 0, 0, 0);
        lockBtn.Click += (_, _) => LockVault();
        Grid.SetColumn(lockBtn, 2);
        header.Children.Add(lockBtn);
        PasswordsRoot.Children.Add(header);

        if (_vaultFormOpen) PasswordsRoot.Children.Add(VaultEntryForm());

        var listHost = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        listHost.Name = "VaultListHost";
        PasswordsRoot.Children.Add(new ScrollViewer
        {
            MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = listHost,
        });
        RenderVaultList();

        // footer: auto-lock, export, import
        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        footer.Children.Add(new TextBlock
        {
            Text = L.T("Автоблокировка:"), Style = VaultStyle("Muted"), FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0),
        });
        var combo = new ComboBox { Style = VaultStyle("SoftCombo"), Width = 130 };
        foreach (var (minutes, label) in new[]
                 { (1, L.T("через 1 мин")), (5, L.T("через 5 мин")), (15, L.T("через 15 мин")),
                   (30, L.T("через 30 мин")), (0, L.T("никогда")) })
        {
            var item = new ComboBoxItem { Content = label, Tag = minutes };
            combo.Items.Add(item);
            if (_settings.VaultAutoLockMinutes == minutes) combo.SelectedItem = item;
        }
        if (combo.SelectedItem == null) combo.SelectedIndex = 1;
        combo.SelectionChanged += (_, _) =>
        {
            TouchVault();
            if (combo.SelectedItem is ComboBoxItem { Tag: int minutes })
            {
                _settings.VaultAutoLockMinutes = minutes;
                _settings.Save();
            }
        };
        footer.Children.Add(combo);
        var export = VaultButton(L.T("Экспорт копии…"), "GhostPill",
            L.T("Зашифрованная копия хранилища — открывается тем же мастер-паролем"));
        export.Margin = new Thickness(10, 0, 0, 0);
        export.Click += (_, _) =>
        {
            var dialog = new SaveFileDialog
            {
                Title = L.T("Экспорт хранилища"),
                FileName = "lagoon-vault.json",
                Filter = L.T("Хранилище Lagoon") + " (*.json)|*.json",
            };
            if (dialog.ShowDialog(this) == true && _vault.ExportEncrypted(dialog.FileName))
                ShowToast("\uE72E", L.T("Менеджер паролей"),
                    L.T("Зашифрованная копия сохранена. Без мастер-пароля её не открыть."));
        };
        footer.Children.Add(export);
        var import = VaultButton(L.T("Импорт…"), "GhostPill");
        import.Margin = new Thickness(6, 0, 0, 0);
        import.Click += (_, _) => PickVaultImport();
        footer.Children.Add(import);
        var leaks = VaultButton(L.T("Проверить утечки"), "GhostPill",
            L.T("По базе Have I Been Pwned. Отправляются только первые 5 символов хэша пароля (k-anonymity) — сам пароль никуда не уходит"));
        leaks.Margin = new Thickness(6, 0, 0, 0);
        leaks.Click += CheckLeaks_Click;
        footer.Children.Add(leaks);
        PasswordsRoot.Children.Add(footer);
        if (_pendingImportPath != null)
            PasswordsRoot.Children.Add(VaultTile(VaultImportPanel(), top: 8));
    }

    private StackPanel? VaultListHost()
    {
        foreach (var child in PasswordsRoot.Children)
            if (child is ScrollViewer { Content: StackPanel host }) return host;
        return null;
    }

    private void RenderVaultList()
    {
        var host = VaultListHost();
        if (host == null) return;
        host.Children.Clear();
        var entries = PasswordVault.Search(_vault.Entries, _vaultSearch);
        if (entries.Count == 0)
        {
            host.Children.Add(VaultMuted(_vault.Entries.Count == 0
                ? L.T("Пока пусто — добавьте первую запись.")
                : L.T("Ничего не нашлось."), 12));
            Remeasure();
            return;
        }
        foreach (var entry in entries) host.Children.Add(VaultEntryRow(entry));
        Remeasure();
    }

    private UIElement VaultEntryRow(VaultEntry entry)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var body = new StackPanel();
        body.Children.Add(new TextBlock
        {
            Text = entry.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (entry.Login.Length > 0)
            body.Children.Add(new TextBlock
            {
                Text = entry.Login, Style = VaultStyle("Muted"), FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        bool shown = _shownPasswords.Contains(entry.Id);
        body.Children.Add(new TextBlock
        {
            Text = shown ? entry.Password : new string('•', Math.Clamp(entry.Password.Length, 6, 16)),
            Style = VaultStyle("Muted"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (entry.Note.Length > 0)
            body.Children.Add(new TextBlock
            {
                Text = entry.Note, Style = VaultStyle("Muted"), FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
            });
        grid.Children.Add(body);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var copyLogin = VaultIcon("\uE77B", L.T("Скопировать логин"));
        copyLogin.Click += (_, _) => CopyVaultText(entry.Login, secret: false);
        var copyPassword = VaultIcon("\uE8C8", L.T("Скопировать пароль"));
        copyPassword.Click += (_, _) => CopyVaultText(entry.Password, secret: true);
        var show = VaultIcon(shown ? "\uED1A" : "\uE7B3", shown ? L.T("Скрыть пароль") : L.T("Показать пароль"));
        show.Click += (_, _) =>
        {
            if (!_shownPasswords.Remove(entry.Id)) _shownPasswords.Add(entry.Id);
            RenderVaultList();
        };
        var edit = VaultIcon("\uE70F", L.T("Изменить"));
        edit.Click += (_, _) =>
        {
            _editingId = entry.Id;
            _vaultFormOpen = true;
            RenderPasswords();
        };
        var delete = VaultIcon("\uE74D", L.T("Удалить"));
        delete.Click += (_, _) =>
        {
            if (MessageBox.Show(this,
                    L.F("Удалить запись «{0}»?", entry.Title), "Lagoon",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            _vault.Delete(entry.Id);
            _shownPasswords.Remove(entry.Id);
            RenderPasswords();
        };
        buttons.Children.Add(copyLogin);
        buttons.Children.Add(copyPassword);
        buttons.Children.Add(show);
        buttons.Children.Add(edit);
        buttons.Children.Add(delete);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);

        return new Border
        {
            Style = VaultStyle("Tile"), Padding = new Thickness(12, 9, 6, 9),
            Margin = new Thickness(0, 0, 0, 6), Child = grid,
        };
    }

    private void CopyVaultText(string text, bool secret)
    {
        if (text.Length == 0) return;
        try { Clipboard.SetText(text); }
        catch { ShowToast("\uE72E", L.T("Менеджер паролей"), L.T("Буфер обмена занят, попробуйте ещё раз.")); return; }
        if (!secret)
        {
            ShowToast("\uE8C8", L.T("Менеджер паролей"), L.T("Логин скопирован."));
            return;
        }
        _copiedSecret = text;
        _clipboardWipeTimer?.Stop();
        _clipboardWipeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _clipboardWipeTimer.Tick += (_, _) =>
        {
            _clipboardWipeTimer?.Stop();
            try
            {
                if (_copiedSecret != null && Clipboard.ContainsText() &&
                    Clipboard.GetText() == _copiedSecret)
                    Clipboard.Clear();
            }
            catch { /* clipboard busy: leave it */ }
            _copiedSecret = null;
        };
        _clipboardWipeTimer.Start();
        ShowToast("\uE8C8", L.T("Менеджер паролей"),
            L.T("Пароль скопирован. Через 30 секунд буфер обмена очистится."));
    }

    // ---------------------------------------------------------------- add / edit form

    private UIElement VaultEntryForm()
    {
        var existing = _editingId == null ? null : _vault.Entries.FirstOrDefault(e => e.Id == _editingId);
        var panel = new StackPanel();
        panel.Children.Add(VaultCaption(existing == null ? L.T("НОВАЯ ЗАПИСЬ") : L.T("ИЗМЕНИТЬ ЗАПИСЬ")));

        TextBox Field(string tip, string value)
        {
            var box = new TextBox
            {
                Style = VaultStyle("SoftBox"), Height = 32, Text = value, ToolTip = tip,
                Margin = new Thickness(0, 8, 0, 0),
            };
            box.TextChanged += (_, _) => TouchVault();
            return box;
        }

        var title = Field(L.T("Название или сайт"), existing?.Title ?? "");
        var login = Field(L.T("Логин"), existing?.Login ?? "");
        var note = Field(L.T("Заметка"), existing?.Note ?? "");

        // password: masked box + plain mirror behind the show toggle
        var passwordBox = new PasswordBox
        {
            Style = VaultStyle("SoftPasswordBox"), Height = 32, ToolTip = L.T("Пароль"),
            Password = existing?.Password ?? "",
        };
        var passwordPlain = new TextBox
        {
            Style = VaultStyle("SoftBox"), Height = 32, ToolTip = L.T("Пароль"),
            Visibility = Visibility.Collapsed,
        };
        var showToggle = VaultIcon("\uE7B3", L.T("Показать пароль"));
        showToggle.Click += (_, _) =>
        {
            bool show = passwordPlain.Visibility != Visibility.Visible;
            if (show) passwordPlain.Text = passwordBox.Password;
            else passwordBox.Password = passwordPlain.Text;
            passwordPlain.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            passwordBox.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            showToggle.Content = show ? "\uED1A" : "\uE7B3";
        };
        string CurrentPassword() => passwordPlain.Visibility == Visibility.Visible
            ? passwordPlain.Text : passwordBox.Password;
        void SetPassword(string value)
        {
            passwordBox.Password = value;
            passwordPlain.Text = value;
        }

        var passwordRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        passwordRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        passwordRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        passwordRow.Children.Add(passwordBox);
        passwordRow.Children.Add(passwordPlain);
        Grid.SetColumn(showToggle, 1);
        passwordRow.Children.Add(showToggle);

        // generator
        var genRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        genRow.Children.Add(new TextBlock
        {
            Text = L.T("Генератор:"), Style = VaultStyle("Muted"), FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0),
        });
        var lengthBox = new ComboBox { Style = VaultStyle("SoftCombo"), Width = 76 };
        foreach (var len in new[] { 12, 16, 20, 24, 32 })
        {
            var item = new ComboBoxItem { Content = len.ToString(), Tag = len };
            lengthBox.Items.Add(item);
            if (len == 20) lengthBox.SelectedItem = item;
        }
        genRow.Children.Add(lengthBox);
        CheckBox GenCheck(string label)
        {
            var check = new CheckBox
            {
                Content = label, IsChecked = true, Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, FontSize = 12,
            };
            genRow.Children.Add(check);
            return check;
        }
        var genLower = GenCheck("a-z");
        var genUpper = GenCheck("A-Z");
        var genDigits = GenCheck("0-9");
        var genSymbols = GenCheck("!@#");
        var generate = VaultButton(L.T("Сгенерировать"), "ToolChip");
        generate.Margin = new Thickness(12, 0, 0, 0);
        generate.Click += (_, _) =>
        {
            int len = lengthBox.SelectedItem is ComboBoxItem { Tag: int n } ? n : 20;
            SetPassword(PasswordGenerator.Generate(len,
                genLower.IsChecked == true, genUpper.IsChecked == true,
                genDigits.IsChecked == true, genSymbols.IsChecked == true));
        };
        genRow.Children.Add(generate);

        var error = VaultMuted("", 11.5);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var save = VaultButton(L.T("Сохранить"), "AccentPill");
        save.Click += (_, _) =>
        {
            if (title.Text.Trim().Length == 0)
            { error.Text = L.T("Укажите название или сайт."); return; }
            _vault.Upsert(new VaultEntry
            {
                Id = existing?.Id ?? Guid.NewGuid().ToString("N"),
                Title = title.Text.Trim(),
                Login = login.Text.Trim(),
                Password = CurrentPassword(),
                Note = note.Text.Trim(),
            });
            _editingId = null;
            _vaultFormOpen = false;
            RenderPasswords();
        };
        var cancel = VaultButton(L.T("Отмена"), "GhostPill");
        cancel.Margin = new Thickness(8, 0, 0, 0);
        cancel.Click += (_, _) =>
        {
            _editingId = null;
            _vaultFormOpen = false;
            RenderPasswords();
        };
        actions.Children.Add(save);
        actions.Children.Add(cancel);

        panel.Children.Add(title);
        panel.Children.Add(login);
        panel.Children.Add(passwordRow);
        panel.Children.Add(genRow);
        panel.Children.Add(note);
        panel.Children.Add(error);
        panel.Children.Add(actions);
        return VaultTile(panel, top: 8);
    }
}
