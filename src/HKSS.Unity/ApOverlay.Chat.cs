using System;
using System.Collections.Generic;
using UnityEngine;

namespace HKSS.Unity;

internal sealed partial class ApOverlay
{
    private const string ChatInputControlName = "HKSS_AP_ChatInput";
    private const int MaxChatHistory = 20;

    private Vector2 _chatScroll;
    private int _lastChatLineCount;
    private bool _chatFilterOnlyChatAndHints;
    private string _chatInput = string.Empty;
    private bool _focusChatInput;
    private readonly List<string> _sentHistory = new();
    private int _historyIndex = -1;

    private void DrawChatTab(ApManager ap)
    {
        ap.MarkChatRead();

        GUILayout.BeginHorizontal();
        _chatFilterOnlyChatAndHints = UiTheme.Toggle(_chatFilterOnlyChatAndHints, "Chat & hints only");
        GUILayout.FlexibleSpace();
        if (UiTheme.Button("!hint", GUILayout.Width(58f), GUILayout.Height(24f)))
        {
            if (!_chatInput.StartsWith("!hint", StringComparison.OrdinalIgnoreCase))
                _chatInput = "!hint " + _chatInput.TrimStart();
            _focusChatInput = true;
        }
        GUILayout.EndHorizontal();

        var lines = ap.ChatLogs;
        if (lines.Count != _lastChatLineCount)
        {
            _lastChatLineCount = lines.Count;
            _chatScroll.y = float.MaxValue;
        }

        GUILayout.BeginVertical(UiTheme.InsetBoxStyle, GUILayout.ExpandHeight(true));
        _chatScroll = GUILayout.BeginScrollView(_chatScroll, GUILayout.ExpandHeight(true));
        bool any = false;
        for (int i = 0; i < lines.Count; i++)
        {
            ChatLogLine line = lines[i];
            if (_chatFilterOnlyChatAndHints && !line.IsChatOrHint) continue;
            GUILayout.Label(line.Text, line.IsChatOrHint ? UiTheme.BodyStyle : UiTheme.DimStyle);
            any = true;
        }
        if (!any)
        {
            GUILayout.Label(
                ap.Client.IsConnected ? "No messages yet. Type below or use !hint <item>." : "Connect to a room to chat.",
                UiTheme.DimStyle);
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();

        GUILayout.Space(5f);
        bool connected = ap.Client.IsConnected;
        bool submitFromKey = false;
        Event current = Event.current;
        if (connected && current.type == EventType.KeyDown
            && string.Equals(GUI.GetNameOfFocusedControl(), ChatInputControlName, StringComparison.Ordinal))
        {
            if (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter)
            {
                submitFromKey = true;
                current.Use();
            }
            else if (current.keyCode == KeyCode.UpArrow && _sentHistory.Count > 0)
            {
                _historyIndex = _historyIndex < 0 ? _sentHistory.Count - 1 : Math.Max(0, _historyIndex - 1);
                _chatInput = _sentHistory[_historyIndex];
                current.Use();
            }
            else if (current.keyCode == KeyCode.DownArrow && _historyIndex >= 0)
            {
                _historyIndex++;
                if (_historyIndex >= _sentHistory.Count)
                {
                    _historyIndex = -1;
                    _chatInput = string.Empty;
                }
                else
                {
                    _chatInput = _sentHistory[_historyIndex];
                }
                current.Use();
            }
        }

        GUI.enabled = connected;
        GUILayout.BeginHorizontal();
        GUI.SetNextControlName(ChatInputControlName);
        _chatInput = UiTheme.TextField(_chatInput ?? string.Empty, 400);
        if (_focusChatInput)
        {
            GUI.FocusControl(ChatInputControlName);
            _focusChatInput = false;
        }
        bool clickedSend = UiTheme.PrimaryButton("Send", GUILayout.Width(64f), GUILayout.Height(25f));
        GUILayout.EndHorizontal();
        GUI.enabled = true;

        if (connected && (submitFromKey || clickedSend))
        {
            string message = (_chatInput ?? string.Empty).Trim();
            if (message.Length > 0 && ap.Client.SendSay(message))
            {
                if (_sentHistory.Count == 0 || !string.Equals(_sentHistory[_sentHistory.Count - 1], message, StringComparison.Ordinal))
                {
                    _sentHistory.Add(message);
                    while (_sentHistory.Count > MaxChatHistory) _sentHistory.RemoveAt(0);
                }
                _historyIndex = -1;
                _chatInput = string.Empty;
                _chatScroll.y = float.MaxValue;
                _focusChatInput = true;
            }
        }
    }
}
