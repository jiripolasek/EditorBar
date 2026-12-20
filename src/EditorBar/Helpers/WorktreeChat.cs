// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

namespace JPSoftworks.EditorBar.Helpers;

internal sealed class WorktreeChat(WorktreeChat.Agent provider, Guid id, DateTimeOffset updated, string? title = null)
{
    internal enum Agent
    {
        Codex,
        Claude,
        Copilot,
    }

    internal enum Activity
    {
        Unknown,
        Working,
        Waiting,
        Finished,
        Interrupted,
        Failed,
    }

    internal Agent Provider { get; } = provider;

    internal string? SourceFile { get; set; }

    internal Activity State { get; set; }

    public string StatusText => this.State == Activity.Waiting ? "Waiting for input" : this.State.ToString();

    public string Name => this.Provider.ToString();

    public string App => this.Provider == Agent.Copilot ? "GitHub Copilot" : this.Name;

    public string Label => $"Open {this.App} chat, {this.StatusText}";

    public string Tooltip => $"Open in {this.App}\n{this.DisplayTitle}\nLast turn: {this.StatusText}\nLast updated {this.Updated.LocalDateTime:g}";

    public string? Title { get; } = string.IsNullOrWhiteSpace(title)
        ? null
        : new string(title!.Take(120).Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();

    internal string DisplayTitle => this.Title ?? this.Id.ToString("D").Substring(0, 8);

    internal Guid Id { get; } = id;

    internal DateTimeOffset Updated { get; set; } = updated;

    internal string Link => this.Provider switch
    {
        Agent.Codex => $"codex://threads/{this.Id:D}",
        Agent.Claude => $"claude://claude.ai/epitaxy/local_{this.Id:D}",
        Agent.Copilot => $"ghapp://sessions/{this.Id:D}",
        _ => throw new InvalidOperationException(),
    };

    internal WorktreeChat Snapshot() => (WorktreeChat)this.MemberwiseClone();
}
