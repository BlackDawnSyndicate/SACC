using System.Collections.ObjectModel;
using System.Windows.Input;
using Sacc.App.Infrastructure;
using Sacc.Core;

namespace Sacc.App.ViewModels;

/// <summary>
/// Saved PNUT servers, picked like saved sessions. Choosing one copies its channel, webhook and optional token into the
/// connection the share loop already uses, so the transport is unchanged. The built-in server (the build's baked defaults)
/// is always first; blank fields fall back to it, so a saved server can carry only what it needs.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The picker's entries: the built-in server, then your saved servers by nickname.</summary>
    public ObservableCollection<string> PnutServerChoices { get; } = new();

    private void RebuildPnutServerChoices()
    {
        PnutServerChoices.Clear();
        PnutServerChoices.Add(BuiltInServerLabel);
        foreach (var s in Settings.PnutServers) PnutServerChoices.Add(s.Nickname);
        Raise(nameof(PnutSelectedServer));
    }

    /// <summary>The built-in server's name, noting when this build has none baked in.</summary>
    public string BuiltInServerLabel => DiscordDefaults.HasAny
        ? PnutServerList.BuiltInName
        : PnutServerList.BuiltInName + " — none in this build";

    /// <summary>The server in use: a saved nickname, or the built-in server when none is selected.</summary>
    public string PnutSelectedServer
    {
        get => string.IsNullOrEmpty(Settings.PnutActiveServer) || PnutServerList.Find(Settings.PnutServers, Settings.PnutActiveServer) is null
            ? BuiltInServerLabel
            : Settings.PnutActiveServer;
        set => SelectPnutServer(value);
    }

    /// <summary>Makes a saved server the one in use (or the built-in server, for its label or any unknown name).
    /// Copies its fields into the connection, saves, and reconnects.</summary>
    public void SelectPnutServer(string? name)
    {
        var saved = name is null || name == BuiltInServerLabel ? null : PnutServerList.Find(Settings.PnutServers, name);
        if (saved is null)
        {
            // Built-in: clear the typed connection, so every blank falls back to the build's baked defaults.
            Settings.PnutActiveServer = "";
            Settings.ShareChannelId = "";
            Settings.ShareWebhookUrl = "";
            Settings.ShareBotToken = "";
            Settings.ShareUseOwnBot = false;
        }
        else
        {
            Settings.PnutActiveServer = saved.Nickname;
            Settings.ShareChannelId = saved.ChannelId;
            Settings.ShareWebhookUrl = saved.WebhookUrl;
            Settings.ShareBotToken = saved.BotToken;
            Settings.ShareUseOwnBot = saved.BotToken.Length > 0;
        }

        Save();
        Raise(nameof(PnutSelectedServer));
        Raise(nameof(ShareChannelId));
        Raise(nameof(ShareWebhookUrl));
        Raise(nameof(ShareBotToken));
        Raise(nameof(ShareUseOwnBot));
        LoadPnutDraft(saved);
        ConfigureShare();
        Status = saved is null
            ? "Using the built-in server."
            : $"Using the saved server \"{saved.Nickname}\".";
    }

    // ---- the editor: a draft that Save writes into the list

    private string _pnutDraftNickname = "", _pnutDraftDisplayName = "", _pnutDraftChannelId = "", _pnutDraftWebhookUrl = "", _pnutDraftBotToken = "";
    /// <summary>The nickname of the saved entry being edited, or null for a new one.</summary>
    private string? _pnutEditing;

    /// <summary>The selected saved server, or null when the built-in server is in use.</summary>
    public PnutServer? ActivePnutServer => PnutServerList.Find(Settings.PnutServers, Settings.PnutActiveServer);

    /// <summary>The character name the editor holds: what your broadcasts show while this server is selected.</summary>
    public string PnutDraftDisplayName { get => _pnutDraftDisplayName; set => Set(ref _pnutDraftDisplayName, value ?? ""); }
    public string PnutDraftNickname { get => _pnutDraftNickname; set => Set(ref _pnutDraftNickname, value ?? ""); }
    public string PnutDraftChannelId { get => _pnutDraftChannelId; set => Set(ref _pnutDraftChannelId, value ?? ""); }
    public string PnutDraftWebhookUrl { get => _pnutDraftWebhookUrl; set => Set(ref _pnutDraftWebhookUrl, value ?? ""); }
    public string PnutDraftBotToken { get => _pnutDraftBotToken; set => Set(ref _pnutDraftBotToken, value ?? ""); }

    /// <summary>Shows a saved entry in the editor (or clears the editor for the built-in server).</summary>
    private void LoadPnutDraft(PnutServer? s)
    {
        _pnutEditing = s?.Nickname;
        PnutDraftNickname = s?.Nickname ?? "";
        PnutDraftDisplayName = s?.DisplayName ?? "";
        PnutDraftChannelId = s?.ChannelId ?? "";
        PnutDraftWebhookUrl = s?.WebhookUrl ?? "";
        PnutDraftBotToken = s?.BotToken ?? "";
    }

    public ICommand NewPnutServerCommand => _newPnutServer ??= new RelayCommand(() =>
    {
        LoadPnutDraft(null);
        Status = "Fill in the new server, then Save server.";
    });

    public ICommand SavePnutServerCommand => _savePnutServer ??= new RelayCommand(() =>
    {
        var entry = new PnutServer
        {
            Nickname = PnutDraftNickname,
            DisplayName = PnutDraftDisplayName,
            ChannelId = PnutDraftChannelId,
            WebhookUrl = PnutDraftWebhookUrl,
            BotToken = PnutDraftBotToken,
        };
        var problem = PnutServerList.Validate(entry, Settings.PnutServers, _pnutEditing);
        if (problem is not null) { Status = problem; return; }

        PnutServerList.Save(Settings.PnutServers, entry, _pnutEditing);
        var saved = PnutServerList.Find(Settings.PnutServers, entry.Nickname.Trim())!;
        RebuildPnutServerChoices();
        SelectPnutServer(saved.Nickname);   // also saves and reconnects
        // Make the own-bot switch obvious: a server with its own token reads through that token (ticking "Use my
        // own Discord bot"); a blank token reads through the built-in bot. New users were surprised by the tick.
        Status = saved.BotToken.Length > 0
            ? $"Saved \"{saved.Nickname}\" — reads use this server's own bot token (\"Use my own Discord bot\" is on). Clear the token to use the built-in bot."
            : $"Saved the server \"{saved.Nickname}\".";
    });

    public ICommand DeletePnutServerCommand => _deletePnutServer ??= new RelayCommand(() =>
    {
        var saved = PnutServerList.Find(Settings.PnutServers, _pnutEditing);
        if (saved is null) { Status = "Pick a saved server to delete. The built-in server can't be deleted."; return; }

        Settings.PnutServers.Remove(saved);
        RebuildPnutServerChoices();
        SelectPnutServer(null);   // back to the built-in server
        Status = $"Deleted the server \"{saved.Nickname}\".";
    });

    private ICommand? _newPnutServer, _savePnutServer, _deletePnutServer;

    /// <summary>Called once at startup: lists the saved servers and loads the one in use into the editor.</summary>
    private void InitPnutServers()
    {
        RebuildPnutServerChoices();
        LoadPnutDraft(PnutServerList.Find(Settings.PnutServers, Settings.PnutActiveServer));
    }
}
