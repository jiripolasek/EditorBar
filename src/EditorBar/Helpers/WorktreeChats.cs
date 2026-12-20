// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Globalization;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace JPSoftworks.EditorBar.Helpers;

internal static class WorktreeChats
{
    internal static Dictionary<string, WorktreeChat[]> Find(GitRepository[] repositories, CancellationToken token)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Read(
            repositories.Select(repository => repository.Root),
            CodexHome,
            Path.Combine(roaming, "Claude", "claude-code-sessions"),
            Path.Combine(Environment.GetEnvironmentVariable("COPILOT_HOME") ?? Path.Combine(profile, ".copilot"), "session-state"),
            token);
    }

    internal static Dictionary<string, WorktreeChat[]> Read(
        IEnumerable<string> roots,
        string codex,
        string claude,
        string copilot,
        CancellationToken token)
    {
        var matches = roots.ToDictionary(root => root, _ => new List<WorktreeChat>(), StringComparer.OrdinalIgnoreCase);
        var paths = matches.Keys.OrderByDescending(root => root.Length).ToArray();
        token.ThrowIfCancellationRequested();
        TryRead(() => CodexThreadIndex.Read(codex, Add, token));
        TryRead(() => ReadClaude(claude, Add, token));
        TryRead(() => ReadCopilot(copilot, Add, token));
        return Refresh(matches.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray()), token, codex);

        void Add(string cwd, WorktreeChat chat)
        {
            if (chat.Id != Guid.Empty && Match(paths, cwd) is { } root)
            {
                matches[root].Add(chat);
            }
        }
    }

    private static string CodexHome => Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");

    internal static Dictionary<string, WorktreeChat[]> Refresh(
        Dictionary<string, WorktreeChat[]> known, CancellationToken token, string? codex = null)
    {
        var threads = new Dictionary<Guid, WorktreeChat>();
        var result = new Dictionary<string, WorktreeChat[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in known)
        {
            var chats = pair.Value.OrderByDescending(chat => chat.Updated).GroupBy(chat => chat.Link)
                .Select(group => group.First().Snapshot()).ToArray();
            result.Add(pair.Key, chats);
            foreach (var chat in chats)
            {
                token.ThrowIfCancellationRequested();
                chat.State = WorktreeChat.Activity.Unknown;
                if (chat.Provider == WorktreeChat.Agent.Codex)
                {
                    threads[chat.Id] = chat;
                }
                else if (chat.SourceFile is { } path)
                {
                    TryRead(() =>
                    {
                        if (chat.Provider == WorktreeChat.Agent.Claude)
                        {
                            using var stream = OpenMetadata(path);
                            using var reader = new JsonTextReader(stream) { MaxDepth = 32 };
                            ChatActivity.Claude(chat, JObject.Load(reader));
                        }
                        else
                        {
                            ChatActivity.Copilot(chat, path);
                        }
                    });
                }
            }
        }

        TryRead(() => CodexThreadIndex.ReadActivity(codex ?? CodexHome, threads, token));
        foreach (var root in known.Keys)
        {
            result[root] = result[root].OrderByDescending(chat => chat.State == WorktreeChat.Activity.Waiting)
                .ThenByDescending(chat => chat.State == WorktreeChat.Activity.Working)
                .ThenByDescending(chat => chat.Updated).ToArray();
        }

        return result;
    }

    internal static string? Match(IEnumerable<string> roots, string directory)
    {
        var path = directory.Replace('/', '\\');
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            path = path.Substring(4);
        }

        if (path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' || path[2] != '\\')
        {
            return null;
        }

        try
        {
            path = Path.GetFullPath(path).TrimEnd('\\');
            return roots.FirstOrDefault(root => path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static void ReadClaude(string home, Action<string, WorktreeChat> add, CancellationToken token)
    {
        foreach (var account in Directory.EnumerateDirectories(home))
        {
            foreach (var project in Directory.EnumerateDirectories(account))
            {
                foreach (var path in Directory.EnumerateFiles(project, "local_*.json"))
                {
                    token.ThrowIfCancellationRequested();
                    TryRead(() =>
                    {
                        var name = Path.GetFileNameWithoutExtension(path);
                        if (!Guid.TryParseExact(name.Substring(6), "D", out var id))
                        {
                            return;
                        }

                        using var stream = OpenMetadata(path);
                        using var json = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 };
                        string? cwd = null;
                        string? session = null;
                        string? title = null;
                        long updated = 0;
                        bool? archived = null;
                        while (json.Read())
                        {
                            if (json.Depth != 1 || json.TokenType != JsonToken.PropertyName)
                            {
                                continue;
                            }

                            switch (json.Value)
                            {
                                case "sessionId": session = json.ReadAsString(); break;
                                case "cwd": cwd = json.ReadAsString(); break;
                                case "lastActivityAt": updated = (long?)json.ReadAsDecimal() ?? 0; break;
                                case "isArchived": archived = json.ReadAsBoolean(); break;
                                case "title": title = json.ReadAsString(); break;
                                default: json.Skip(); break;
                            }

                            if (archived == true || (archived.HasValue && title != null && cwd != null && session != null && updated > 0))
                            {
                                break;
                            }
                        }

                        if (archived == false && cwd != null && name == session && updated is > 0 and <= 253402300799999)
                        {
                            add(cwd, new WorktreeChat(WorktreeChat.Agent.Claude, id, DateTimeOffset.FromUnixTimeMilliseconds(updated), title) { SourceFile = path });
                        }
                    });
                }
            }
        }
    }

    private static void ReadCopilot(string home, Action<string, WorktreeChat> add, CancellationToken token)
    {
        foreach (var directory in Directory.EnumerateDirectories(home))
        {
            token.ThrowIfCancellationRequested();
            if (!Guid.TryParseExact(Path.GetFileName(directory), "D", out var id))
            {
                continue;
            }

            TryRead(() =>
            {
                using var stream = OpenMetadata(Path.Combine(directory, "workspace.yaml"));
                string? cwd = null;
                string? session = null;
                string? updated = null;
                string? title = null;
                while (stream.ReadLine() is { } line)
                {
                    if (line.StartsWith("cwd: ", StringComparison.Ordinal))
                    {
                        cwd = line.Substring(5).Trim();
                        if (cwd.StartsWith("\"", StringComparison.Ordinal))
                        {
                            cwd = JsonConvert.DeserializeObject<string>(cwd);
                        }
                    }
                    else if (line.StartsWith("id: ", StringComparison.Ordinal))
                    {
                        session = line.Substring(4).Trim();
                    }
                    else if (line.StartsWith("updated_at: ", StringComparison.Ordinal))
                    {
                        updated = line.Substring(12).Trim();
                    }
                    else if (line.StartsWith("name: ", StringComparison.Ordinal))
                    {
                        title = line.Substring(6).Trim().Trim('"');
                    }
                }

                if (cwd != null && Guid.TryParseExact(session, "D", out var sessionId) && id == sessionId &&
                    DateTimeOffset.TryParse(updated, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time))
                {
                    add(cwd, new WorktreeChat(WorktreeChat.Agent.Copilot, id, time, title) { SourceFile = Path.Combine(directory, "events.jsonl") });
                }
            });
        }
    }

    private static StreamReader OpenMetadata(string path)
    {
        if (new FileInfo(path).Length > 1024 * 1024)
        {
            throw new InvalidDataException();
        }

        return new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
    }

    internal static void TryRead(Action read)
    {
        try
        {
            read();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
            ArgumentException or OverflowException or FormatException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException)
        {
            // An unavailable app or partially written session should not hide other chats.
        }
    }
}
