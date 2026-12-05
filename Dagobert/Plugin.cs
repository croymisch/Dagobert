using Dagobert.Windows;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using Lumina.Excel.Sheets;
using System;
using System.Linq;

namespace Dagobert;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] public static IMarketBoard MarketBoard { get; private set; } = null!;
    [PluginService] public static IKeyState KeyState { get; private set; } = null!;
    [PluginService] public static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] public static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] public static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] public static IDataManager DataManager { get; private set; } = null!;

#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.
    public static Configuration Configuration { get; private set; } // will never be null
    public static DalamudLinkPayload ConfigLinkPayload { get; private set; } = null!;
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.

    private readonly AutoPinch _autoPinch;

    public readonly WindowSystem WindowSystem = new("Dagobert");
    private ConfigWindow ConfigWindow { get; init; }

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        ConfigWindow = new ConfigWindow();
        WindowSystem.AddWindow(ConfigWindow);

        CommandManager.AddHandler("/dagobert", new CommandInfo(OnDagobertCommand)
        {
            HelpMessage = "Opens the Dagobert configuration window"
        });

        // Register chat link handler for clickable config link
        ConfigLinkPayload = ChatGui.AddChatLinkHandler(0, (id, _) => ToggleConfigUI());

        PluginInterface.UiBuilder.Draw += DrawUI;
        PluginInterface.UiBuilder.OpenMainUi += ToggleConfigUI;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUI;
        ContextMenu.OnMenuOpened += OnContextMenuOpened;

        ECommonsMain.Init(PluginInterface, this);
        _autoPinch = new AutoPinch();
        WindowSystem.AddWindow(_autoPinch);
        AutoRetainerIPC.RetainerProcessingCompleted += OnRetainerProcessingCompleted;
        AutoRetainerIPC.Initialize();
    }

    public void Dispose()
    {
        WindowSystem.RemoveAllWindows();
        _autoPinch.Dispose();
        CommandManager.RemoveHandler("/dagobert");
        ContextMenu.OnMenuOpened -= OnContextMenuOpened;
        AutoRetainerIPC.RetainerProcessingCompleted -= OnRetainerProcessingCompleted;
        AutoRetainerIPC.Dispose();
        ECommonsMain.Dispose();
    }

    private void OnRetainerProcessingCompleted()
    {
        if (!Configuration.AutoPinchAfterRetainerProcessing)
        {
            Svc.Log.Information("AutoRetainer finished processing retainers; automatic AutoPinch is disabled");
            return;
        }

        Svc.Log.Information("Dagobert received AutoRetainer's retainer-processing-completed event; requesting AutoPinch start");
        var wasSuppressed = AutoRetainerIPC.Suppressed();
        var wasMultiModeEnabled = AutoRetainerIPC.MultiModeEnabled();
        var suppressionSet = AutoRetainerIPC.Suppressed(true);
        var multiModeSet = AutoRetainerIPC.MultiModeEnabled(false);
        Svc.Log.Information($"Pausing AutoRetainer for AutoPinch: suppressed={AutoRetainerIPC.Suppressed()}, MultiMode={AutoRetainerIPC.MultiModeEnabled()}");
        if (!suppressionSet || !multiModeSet)
        {
            AutoRetainerIPC.MultiModeEnabled(wasMultiModeEnabled);
            AutoRetainerIPC.Suppressed(wasSuppressed);
            Svc.Log.Error($"AutoPinch was not started because AutoRetainer could not be paused (suppressedSet={suppressionSet}, multiModeSet={multiModeSet})");
            return;
        }
        _autoPinch.StartPinchingRetainers(wasSuppressed, wasMultiModeEnabled);
    }

    private void OnDagobertCommand(string command, string args)
    {
        // in response to the slash command, just toggle the display status of our main ui
        ToggleConfigUI();
    }

    private void OnContextMenuOpened(IMenuOpenedArgs args)
    {
        if (!Configuration.ShowInventoryContextMenuEntry)
            return;

        if (args.MenuType != ContextMenuType.Inventory)
            return;

        var itemId = (args.Target as MenuTargetInventory)?.TargetItem?.BaseItemId ?? 0u;
        if (itemId == 0)
            return;

        if (!DataManager.GetExcelSheet<Item>().TryGetRow(itemId, out var item))
            return;

        var isConfigured = Configuration.ItemPriceLimits.Any(limit => limit.ItemId == itemId);
        args.AddMenuItem(new MenuItem
        {
            Name = isConfigured ? "Configure Dagobert price limits" : "Add Dagobert price limits",
            PrefixChar = 'D',
            IsEnabled = !item.IsUntradable,
            OnClicked = GetPriceLimitMenuItemClickedHandler(itemId),
        });
    }

    private Action<IMenuItemClickedArgs> GetPriceLimitMenuItemClickedHandler(uint itemId)
    {
        return _ =>
        {
            try
            {
                var added = Configuration.GetItemPriceLimit(itemId) == null;
                Configuration.GetOrAddItemPriceLimit(itemId);
                Configuration.Save();
                ConfigWindow.IsOpen = true;

                var message = added ? ": Added to Dagobert price limits." : ": Already in Dagobert price limits.";
                ChatGui.Print(new SeStringBuilder()
              .AddItemLink(itemId, false)
              .AddText(message)
              .Build());
            }
            catch (Exception ex)
            {
                Svc.Log.Error(ex, $"Failed to add item {itemId} to Dagobert price limits");
            }
        };
    }

    private void DrawUI()
    {
        WindowSystem.Draw();
    }

    public void ToggleConfigUI() => ConfigWindow.Toggle();
}
