using System;
using System.Linq;
using System.Text.RegularExpressions;

using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Game.ClientState.Objects;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;

using Whisperglass.SeFunctions;

namespace Whisperglass;

internal class ChatListener : IDisposable
{
    private static readonly Regex UnicodePrivateUseArea = new(@"[\uE000-\uF8FF]+", RegexOptions.Compiled);
    private static readonly Regex PlayerWithClassAbbreviation = new("^\uE0E1[A-Z]{3} ", RegexOptions.Compiled);

    private readonly Configuration configuration;
    private readonly PluginState pluginState;
    private readonly IChatGui chatGui;
    private readonly ChatLog chatLog;
    private readonly IObjectTable objectTable;
    private readonly ITargetManager targetManager;
    private readonly ICondition condition;
    private readonly INotificationManager notifications;
    private readonly AlertAudio audio;

    internal ChatListener(Configuration configuration, PluginState pluginState, IObjectTable objectTable,
        IChatGui chatGui, ChatLog chatLog, ITargetManager targetManager, ICondition condition, INotificationManager notifications, AlertAudio audio)
    {
        this.configuration = configuration;
        this.condition = condition;
        this.notifications = notifications;
        this.audio = audio;
        this.pluginState = pluginState;
        this.objectTable = objectTable;
        this.chatGui = chatGui;
        this.chatLog = chatLog;
        this.targetManager = targetManager;
        chatGui.ChatMessage += OnChatMessage;
    }

    public void Dispose()
    {
        chatGui.ChatMessage -= OnChatMessage;
    }

    private void OnChatMessage(IHandleableChatMessage chat)
    {
        var type = chat.LogKind;

        if (configuration.AllowedChatTypes.Contains(type))
        {
            PlayerPayload? playerPayload;

            if (objectTable.LocalPlayer != null && chat.Sender.ToString() == objectTable.LocalPlayer.Name.TextValue)
            {
                playerPayload = new PlayerPayload(objectTable.LocalPlayer.Name.TextValue, objectTable.LocalPlayer.HomeWorld.RowId);
            }
            else
            {
                playerPayload = chat.Sender.Payloads.SingleOrDefault(x => x is PlayerPayload) as PlayerPayload
                    ?? chat.Message.Payloads.FirstOrDefault(x => x is PlayerPayload) as PlayerPayload;
            }

            var playerName = playerPayload != null ? playerPayload.PlayerName : chat.Sender.ToString();

            playerName = PlayerWithClassAbbreviation.Replace(playerName, "");

            playerName = UnicodePrivateUseArea.Replace(playerName, "");

            var chatEntry = new ChatEntry(playerName, chat.Message.ToString(), type, DateTime.UtcNow, false);
            chatLog.Add(playerName, chatEntry, type == XivChatType.TellOutgoing ? objectTable.LocalPlayer?.Name.TextValue : null);

            if (type == XivChatType.TellOutgoing && objectTable.LocalPlayer != null)
            {
                string selfName = objectTable.LocalPlayer.Name.TextValue;
                if (selfName != playerName) chatLog.Add(selfName, chatEntry, mirror: true);
            }

            var signals = chatLog.Signals;
            signals.ChangePlayer(objectTable.LocalPlayer?.Name.TextValue ?? "");
            var target = pluginState.Visible ? targetManager.Target : null;
            var scene = chatEntry.RecordedScene > 0 ? chatLog.Recorder.Active : null;
            var alert = signals.Receive(chatEntry, scene,
                target?.ObjectKind == ObjectKind.Pc && target.Name.TextValue == playerName,
                condition[ConditionFlag.InCombat],
                condition[ConditionFlag.WatchingCutscene] || condition[ConditionFlag.WatchingCutscene78] ||
                condition[ConditionFlag.OccupiedInCutSceneEvent], Environment.TickCount64);
            if (alert is not { } hit) return;
            audio.Play(hit.Sound);
            string speaker = type == XivChatType.TellOutgoing ? signals.Self : playerName;
            if (hit.Pulse)
            {
                var until = Environment.TickCount64 + 2000;
                foreach (var window in configuration.Windows.Values)
                    if (window.PlayerNames.Any(n => configuration.Current(n) == configuration.Current(speaker)))
                        window.PulseUntil = until;
            }
            if (hit.Popup) notifications.AddNotification(new Notification
            {
                Title = "Whisperglass | " + hit.Reason,
                Content = "New message from " + configuration.Display(speaker)
            });
        }
    }
}
