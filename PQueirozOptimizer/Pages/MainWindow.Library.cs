using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Biblioteca: todos os jogos instalados (Steam, Epic, GOG, Ubisoft e adicionados à mão) num só lugar.</summary>
public partial class MainWindow
{
    private string _libraryStore = "";
    private string _libraryQuery = "";
    private string _librarySort = "recent";
    private string? _librarySelected;

    private void ShowLibrary()
    {
        PageTitle.Text = "Biblioteca";
        PageBadge.Visibility = Visibility.Collapsed;
        PageActions.Children.Clear();
        PageActions.Children.Add(QuietIcon(Glyphs.Refresh, "Procurar jogos de novo", () => NavigateTo("library")));
        var add = IconButton(Glyphs.Add, L("Adicionar jogo", "Add game"));
        add.Margin = new Thickness(8, 0, 0, 0);
        add.Click += (_, _) => AddLibraryGame();
        PageActions.Children.Add(add);
        var root = new StackPanel();
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
        root.Children.Add(LoadingRows(L("Procurando jogos instalados…", "Looking for installed games…")));
        _ = Task.Run(() => { var games = GameLibraryService.Scan(); return (Games: games, Played: LibraryLastPlayed(games)); }).ContinueWith(t =>
        {
            // A página pode ter sido trocada ou remontada durante a busca
            if (_currentPage != "library" || !ContentHost.Children.Contains(root)) return;
            root.Children.Clear();
            if (!t.IsCompletedSuccessfully) { root.Children.Add(ErrorState(L("Não foi possível ler a biblioteca", "Could not read the library"), t.Exception?.InnerException?.Message ?? "", ShowLibrary)); return; }
            RenderLibrary(root, t.Result.Games, t.Result.Played);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    // ================= Último jogado =================
    private static string LibraryPlayedPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PQueirozOptimizer", "library-played.json");
    private static string LibraryKey(LibraryGame game) => game.Store + "|" + game.Id;

    /// <summary>
    /// Quando cada jogo foi aberto pela última vez: o que a Steam anota no manifesto do jogo, as sessões dos perfis e as
    /// aberturas feitas por esta página. Jogo sem registro fica sem data (nada é estimado). Só leitura; roda fora da interface.
    /// </summary>
    private static Dictionary<string, DateTime> LibraryLastPlayed(List<LibraryGame> games)
    {
        var played = LoadLibraryPlayed();
        void Keep(LibraryGame game, DateTime at) { var key = LibraryKey(game); if (!played.TryGetValue(key, out var known) || known < at) played[key] = at; }
        var sessions = Engine.GameSessionLog.Default.Sessions.GroupBy(s => s.ProfileId).ToDictionary(g => g.Key, g => g.Max(s => s.Start));
        var profiles = Engine.ProfileStore.Default.Profiles.Where(p => sessions.ContainsKey(p.Id)).ToList();
        foreach (var game in games)
        {
            if (game.Store == "Steam")
            {
                try
                {
                    // ...\steamapps\common\Jogo: o manifesto fica duas pastas acima
                    var apps = Path.GetDirectoryName(Path.GetDirectoryName(game.InstallDir.TrimEnd('\\', '/')));
                    var manifest = apps is null ? null : Path.Combine(apps, "appmanifest_" + game.Id + ".acf");
                    if (manifest != null && File.Exists(manifest) &&
                        System.Text.RegularExpressions.Regex.Match(File.ReadAllText(manifest), "\"LastPlayed\"\\s+\"(\\d{1,12})\"") is { Success: true } m && long.Parse(m.Groups[1].Value) is > 0 and < 253402300799 and var seconds)
                        Keep(game, DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            }
            foreach (var profile in profiles.Where(p => GameLibraryService.BelongsTo(game, p.Processes))) Keep(game, sessions[profile.Id]);
        }
        return played;
    }

    private static Dictionary<string, DateTime> LoadLibraryPlayed()
    {
        try { return File.Exists(LibraryPlayedPath) ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(LibraryPlayedPath)) ?? new() : new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return new(); }
    }

    private void RememberLibraryPlayed(LibraryGame game)
    {
        try
        {
            var played = LoadLibraryPlayed();
            played[LibraryKey(game)] = DateTime.Now;
            Directory.CreateDirectory(Path.GetDirectoryName(LibraryPlayedPath)!);
            SafeFile.WriteAllText(LibraryPlayedPath, System.Text.Json.JsonSerializer.Serialize(played));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _log.Write("WARN", "Biblioteca: último jogado não foi salvo: " + ex.Message); }
    }

    private static string PlayedText(DateTime at)
    {
        var days = (DateTime.Today - at.Date).Days;
        return days <= 0 ? L("Jogado hoje", "Played today") : days == 1 ? L("Jogado ontem", "Played yesterday")
            : days < 30 ? L($"Jogado há {days} dias", $"Played {days} days ago") : L($"Jogado em {at:dd/MM/yyyy}", $"Played on {at:yyyy-MM-dd}");
    }

    private static string StoreName(LibraryGame game) => game.IsManual ? L("Adicionado à mão", "Added manually") : game.Store;

    private Func<Task<System.Windows.Media.Imaging.BitmapSource?>> LibraryArt(LibraryGame game) => game.Store == "Steam" && int.TryParse(game.Id, out var appId)
        ? () => GameArtService.SteamBannerAsync(appId)
        : async () => await Task.Run(() => GameLibraryService.GuessExecutable(game)) is { } exe ? await GameArtService.ExecutableArtAsync(exe) : null;

    // ================= Página =================
    private void RenderLibrary(StackPanel root, List<LibraryGame> games, Dictionary<string, DateTime> played)
    {
        if (games.Count == 0)
        {
            var add = IconButton(Glyphs.Add, L("Adicionar jogo", "Add game"), primary: true);
            add.Click += (_, _) => AddLibraryGame();
            root.Children.Add(EmptyState(Glyphs.Game, L("Nenhum jogo encontrado", "No games found"),
                L("Procuramos na Steam, Epic Games, GOG e Ubisoft Connect. Jogos de outras lojas podem ser adicionados pelo executável.", "We looked in Steam, Epic Games, GOG and Ubisoft Connect. Games from other stores can be added by their executable."), add));
            return;
        }
        DateTime? Played(LibraryGame g) => played.TryGetValue(LibraryKey(g), out var at) ? at : null;
        // O escolhido (ou o último jogado) fica no alto com a única ação principal da página
        var selected = games.FirstOrDefault(g => LibraryKey(g) == _librarySelected) ?? games.OrderByDescending(g => Played(g) ?? DateTime.MinValue).First();
        var lead = new StackPanel();
        root.Children.Add(lead);

        var sort = new ComboBox { Width = 190 };
        System.Windows.Automation.AutomationProperties.SetName(sort, L("Ordenar por", "Sort by"));
        foreach (var (id, title) in new[] { ("recent", L("Jogado por último", "Last played")), ("name", L("Nome", "Name")), ("store", L("Loja", "Store")) })
            sort.Items.Add(new ComboBoxItem { Content = title, Tag = id, IsSelected = id == _librarySort });
        var chips = new WrapPanel { Margin = new Thickness(0, 12, 0, 12) };
        var grid = HomeGrid(200);
        grid.AllowedColumns = null; grid.MaxColumns = 6; grid.ColumnGap = grid.RowGap = AppearanceService.Space(12);
        var none = Text(L("Nenhum jogo com esse nome ou loja.", "No games with that name or store."), 13, "MutedBrush");
        var stores = games.GroupBy(g => g.Store).OrderByDescending(g => g.Count()).Select(g => (Store: g.Key, Count: g.Count())).ToList();
        var marks = new Dictionary<string, Action<bool>>();

        void Select(LibraryGame game)
        {
            selected = game; _librarySelected = LibraryKey(game);
            foreach (var (key, mark) in marks) mark(key == _librarySelected);
            lead.Children.Clear(); lead.Children.Add(LibraryLead(game, Played(game)));
        }
        void Render()
        {
            chips.Children.Clear();
            foreach (var (store, count) in stores.Prepend(("", games.Count)))
            {
                var s = store;
                var label = store.Length == 0 ? L($"Todos · {count}", $"All · {count}") : $"{(store == "Manual" ? L("Adicionados", "Added") : store)} · {count}";
                chips.Children.Add(GamesChip(label, store == _libraryStore, () => { _libraryStore = s; Render(); }));
            }
            chips.Visibility = stores.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            grid.Children.Clear(); marks.Clear();
            var query = _libraryQuery.Trim();
            var visible = games.Where(g => (_libraryStore.Length == 0 || g.Store == _libraryStore) && (query.Length == 0 || g.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)));
            visible = _librarySort switch
            {
                "name" => visible.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
                "store" => visible.OrderBy(g => g.Store, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
                _ => visible.OrderByDescending(g => Played(g) ?? DateTime.MinValue).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            };
            foreach (var game in visible) grid.Children.Add(LibraryTile(game, Played(game), LibraryKey(game) == LibraryKey(selected), () => Select(game), marks));
            none.Visibility = grid.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        // Loja que sumiu desde a última visita: volta para todas
        if (_libraryStore.Length > 0 && stores.All(s => s.Store != _libraryStore)) _libraryStore = "";
        var bar = new DockPanel();
        DockPanel.SetDock(sort, Dock.Right); bar.Children.Add(sort);
        var search = GamesSearch(_libraryQuery, "Buscar jogo", text => { _libraryQuery = text; Render(); });
        search.Margin = new Thickness(0, 0, 12, 0);
        // O limite fica na coluna: MaxWidth com Stretch centralizaria o campo no espaço que sobra
        var searchHost = new Grid();
        searchHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 432 });
        searchHost.Children.Add(search);
        bar.Children.Add(searchHost);
        sort.SelectionChanged += (_, _) => { if (sort.SelectedItem is ComboBoxItem { Tag: string id }) { _librarySort = id; Render(); } };
        root.Children.Add(bar); root.Children.Add(chips);
        if (stores.Count <= 1) grid.Margin = new Thickness(0, 12, 0, 0);
        root.Children.Add(none); root.Children.Add(grid);
        lead.Children.Add(LibraryLead(selected, Played(selected)));
        Render();
    }

    /// <summary>O jogo escolhido: capa grande, loja, último jogado e as ações.</summary>
    private Border LibraryLead(LibraryGame game, DateTime? played)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var art = GameBanner(game.Name, 112, 8, LibraryArt(game)); art.Width = 240; art.Margin = new Thickness(0, 0, 24, 0);
        row.Children.Add(art);
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Text(game.Name, 20, "TextBrush", FontWeights.SemiBold, wrap: true); name.Tag = Translator.SystemDataTag;
        body.Children.Add(name);
        var info = Text(StoreName(game) + (played is { } at ? " · " + PlayedText(at) : ""), 13, "MutedBrush", wrap: true); info.Margin = new Thickness(0, 4, 0, 0); info.Tag = Translator.SystemDataTag;
        body.Children.Add(info);
        var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, -8) };
        void Add(Button button) { button.Margin = new Thickness(0, 0, 8, 8); actions.Children.Add(button); }
        var opensStore = GameLibraryService.OpensStoreApp(game);
        var play = IconButton(opensStore ? Glyphs.OpenInNew : Glyphs.Play, opensStore ? L("Abrir na loja", "Open in store") : L("Jogar", "Play"), primary: true);
        if (opensStore) play.ToolTip = L("Abre o " + game.Store + ", onde o jogo está instalado: esta loja não permite abrir um jogo direto por fora.", "Opens " + game.Store + ", where the game is installed: this store doesn't allow launching a game directly from outside.");
        play.Click += async (_, _) => { SetBusy(play, true); try { await PlayLibraryGameAsync(game); } finally { SetBusy(play, false); } };
        Add(play);
        var folder = GhostButton(L("Abrir pasta", "Open folder"), Glyphs.Folder);
        folder.ToolTip = Tr("Abrir a pasta do jogo");
        folder.Click += (_, _) =>
        {
            if (Directory.Exists(game.InstallDir))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + game.InstallDir + "\"") { UseShellExecute = false });
        };
        Add(folder);
        if (game.IsManual)
        {
            var remove = DangerButton(Glyphs.Delete, "Tirar da biblioteca");
            remove.Click += (_, _) => { GameLibraryService.RemoveCustom(game.Id); ShowLibrary(); };
            Add(remove);
        }
        body.Children.Add(actions);
        Grid.SetColumn(body, 1); row.Children.Add(body);
        var card = HomeCard(row, "HeroBrush");
        card.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        return card;
    }

    /// <summary>
    /// Capa na grade: um clique escolhe o jogo (as ações aparecem no alto); com o mouse ou o foco em cima surge o botão de
    /// jogar, e o duplo clique joga direto.
    /// </summary>
    private Border LibraryTile(LibraryGame game, DateTime? played, bool selected, Action select, Dictionary<string, Action<bool>> marks)
    {
        var body = new StackPanel();
        var cover = new Grid();
        cover.Children.Add(GameBanner(game.Name, 96, 8, LibraryArt(game)));
        var opensStore = GameLibraryService.OpensStoreApp(game);
        var play = SecondaryButton(opensStore ? Glyphs.OpenInNew : Glyphs.Play, opensStore ? L("Abrir na loja", "Open in store") : L("Jogar", "Play"));
        play.HorizontalAlignment = HorizontalAlignment.Right; play.VerticalAlignment = VerticalAlignment.Bottom; play.Margin = new Thickness(0, 0, 8, 8); play.Visibility = Visibility.Hidden;
        System.Windows.Automation.AutomationProperties.SetName(play, L("Jogar ", "Play ") + game.Name);
        play.Click += async (_, _) => { select(); await PlayLibraryGameAsync(game); };
        cover.Children.Add(play);
        body.Children.Add(cover);
        // Traço de destaque sob a capa: marca o escolhido sem depender só da cor da borda
        var bar = new Border { Height = 2, Margin = new Thickness(0, 6, 0, 6) };
        bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        body.Children.Add(bar);
        var name = Text(game.Name, 14, "TextBrush", FontWeights.Medium); name.ToolTip = game.Name; name.Tag = Translator.SystemDataTag;
        body.Children.Add(name);
        var info = Text(StoreName(game) + (played is { } at ? " · " + PlayedText(at) : ""), 13, "MutedBrush"); info.Margin = new Thickness(0, 2, 0, 0); info.Tag = Translator.SystemDataTag;
        body.Children.Add(info);
        var tile = HomeCard(body);
        tile.Padding = new Thickness(AppearanceService.Space(12));
        MakeClickable(tile, select);
        System.Windows.Automation.AutomationProperties.SetName(tile, game.Name);
        void Reveal() => play.Visibility = tile.IsMouseOver || tile.IsKeyboardFocusWithin ? Visibility.Visible : Visibility.Hidden;
        tile.MouseEnter += (_, _) => Reveal(); tile.MouseLeave += (_, _) => Reveal(); tile.IsKeyboardFocusWithinChanged += (_, _) => Reveal();
        tile.MouseLeftButtonDown += async (_, e) => { if (e.ClickCount == 2) { e.Handled = true; await PlayLibraryGameAsync(game); } };
        void Mark(bool on)
        {
            bar.Opacity = on ? 1 : 0;
            System.Windows.Automation.AutomationProperties.SetItemStatus(tile, on ? L("Selecionado", "Selected") : "");
        }
        Mark(selected);
        marks[LibraryKey(game)] = Mark;
        return tile;
    }

    private bool _libraryLaunching;

    private async Task PlayLibraryGameAsync(LibraryGame game)
    {
        if (_libraryLaunching) return;
        _libraryLaunching = true;
        try
        {
            // Jogo de um perfil com ativação automática: o Modo Jogo do perfil liga antes do jogo abrir
            Engine.UserProfile? profile = null;
            if (!GameLibraryService.OpensStoreApp(game))
                profile = await Task.Run(() => Engine.ProfileStore.Default.Profiles.FirstOrDefault(p => p.AutoGameMode && GameLibraryService.BelongsTo(game, p.Processes)));
            if (profile != null)
            {
                await OnProfileGameStarted(profile);
                // Sem o observador ligado, ninguém desliga o Modo Jogo quando o jogo fechar: liga o observador para isso
                if (_gameWatcher is null) StartGameWatcher();
            }
            try
            {
                GameLibraryService.Launch(game);
                RememberLibraryPlayed(game);
                OperationStatus.Text = L("Abrindo ", "Launching ") + game.Name;
                _log.Write("INFO", "Biblioteca: abrindo " + game.Name + " (" + game.Store + ")");
                if (profile != null) _ = ReleaseIfGameNeverStartsAsync(profile);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException or System.Runtime.InteropServices.COMException or IOException)
            {
                ShowToast(game.Name, ex.Message, "Danger");
                if (profile != null) await OnProfileGameExited(profile.Id);
            }
        }
        finally { _libraryLaunching = false; }
    }

    private void AddLibraryGame()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L("Programas (*.exe)|*.exe", "Programs (*.exe)|*.exe"), Title = L("Escolha o executável do jogo", "Choose the game's executable") };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            GameLibraryService.AddCustom(dialog.FileName);
            ShowLibrary();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast(L("Biblioteca", "Library"), ex.Message, "Danger");
        }
    }

    /// <summary>
    /// O Modo Jogo foi ligado antes do jogo abrir: se em 3 minutos o observador não vir o jogo (abertura cancelada no
    /// inicializador, erro, jogo fechado antes da primeira verificação), os ajustes temporários são desfeitos.
    /// </summary>
    private async Task ReleaseIfGameNeverStartsAsync(Engine.UserProfile profile)
    {
        var deadline = DateTime.Now.AddMinutes(3);
        while (DateTime.Now < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (_autoSessionProfile != profile.Id) return; // já restaurado ou outra sessão
            if (_gameWatcher?.ActiveProfileId == profile.Id) return; // o observador viu o jogo e cuida da saída
        }
        if (_autoSessionProfile == profile.Id && _gameWatcher?.ActiveProfileId != profile.Id)
        {
            _log.Write("WARN", $"Perfil {profile.Name}: o jogo não abriu em 3 minutos; Modo Jogo restaurado");
            await OnProfileGameExited(profile.Id);
        }
    }
}
