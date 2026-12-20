// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace JPSoftworks.EditorBar.Helpers;

internal static class CodexThreadIndex
{
    private const string Library = "winsqlite3.dll";
    private const int ReadOnly = 1;
    private const int Row = 100;

    internal static void Read(string home, Action<string, WorktreeChat> add, CancellationToken token)
    {
        // Codex stores the sidebar name separately from the opening message in title.
        const string columns = "SELECT cwd, id, updated_at, ";
        const string source = ", rollout_path FROM threads " +
            "WHERE archived = 0 AND source IN ('cli','vscode','app','desktop') ORDER BY updated_at DESC LIMIT 10000";
        Query(home, "state_", columns + "substr(name, 1, 120)" + source, token, ReadThread, columns + "NULL" + source);

        void ReadThread(Statement statement)
        {
            var seconds = Integer(statement, 2);
            if (seconds is > 0 and <= 253402300799 &&
                Guid.TryParseExact(Marshal.PtrToStringUni(Text(statement, 1)), "D", out var id) &&
                Marshal.PtrToStringUni(Text(statement, 0)) is { } cwd)
            {
                var title = Marshal.PtrToStringUni(Text(statement, 3));
                var chat = new WorktreeChat(WorktreeChat.Agent.Codex, id, DateTimeOffset.FromUnixTimeSeconds(seconds), title);
                var path = Marshal.PtrToStringUni(Text(statement, 4));
                if (path != null && path.EndsWith($"{id:D}.jsonl", StringComparison.OrdinalIgnoreCase))
                {
                    var match = Regex.Match(path, @"[\\/]sessions[\\/](\d{4}[\\/]\d{2}[\\/]\d{2}[\\/]rollout-[\dT-]+-[a-fA-F0-9-]{36}\.jsonl)\z");
                    if (match.Success)
                    {
                        chat.SourceFile = Path.Combine(home, "sessions", match.Groups[1].Value);
                    }
                }

                add(cwd, chat);
            }
        }
    }

    internal static void ReadActivity(string home, Dictionary<Guid, WorktreeChat> chats, CancellationToken token)
    {
        if (chats.Count == 0)
        {
            return;
        }

        // Only validated GUIDs enter the query. Seek the last indexed turn for each matching thread.
        var ids = string.Join(",", chats.Keys.Select(id => $"('{id:D}')"));
        var query = $"WITH wanted(id) AS (VALUES {ids}) " +
            "SELECT id, (SELECT status FROM thread_turns WHERE thread_id = wanted.id ORDER BY rollout_ordinal DESC LIMIT 1), " +
            "(SELECT coalesce(completed_at_ms, created_at_ms) FROM thread_items WHERE thread_id = wanted.id ORDER BY rollout_ordinal DESC LIMIT 1) " +
            "FROM wanted";
        Query(home, "thread_history_", query, token, statement =>
        {
            var chat = chats[Guid.Parse(Marshal.PtrToStringUni(Text(statement, 0))!)];
            var timestamp = Integer(statement, 2);
            var last = timestamp is > 0 and <= 253402300799999 ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp) : chat.Updated;
            chat.State = ChatActivity.Codex(Marshal.PtrToStringUni(Text(statement, 1)), last, chat.SourceFile);
            if (last > chat.Updated)
            {
                chat.Updated = last;
            }
        });
    }

    private static void Query(string home, string prefix, string query, CancellationToken token, Action<Statement> row, string? fallback = null)
    {
        var path = Directory.EnumerateFiles(home, prefix + "*.sqlite")
            .Where(file => int.TryParse(Path.GetFileNameWithoutExtension(file).Substring(prefix.Length), out _))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        if (path == null)
        {
            return;
        }

        var result = Open(path, out var database, ReadOnly, IntPtr.Zero);
        using (database)
        {
            if (result != 0)
            {
                return;
            }

            result = Prepare(database, query, -1, out var statement, IntPtr.Zero);
            if (result != 0 && fallback != null)
            {
                statement.Dispose();
                result = Prepare(database, fallback, -1, out statement, IntPtr.Zero);
            }

            using (statement)
            {
                if (result != 0)
                {
                    return;
                }

                while (Step(statement) == Row)
                {
                    token.ThrowIfCancellationRequested();
                    row(statement);
                }
            }
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Library, EntryPoint = "sqlite3_open_v2", ExactSpelling = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out Database database, int flags, IntPtr vfs);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Library, EntryPoint = "sqlite3_prepare16_v2", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int Prepare(Database database, string sql, int bytes, out Statement statement, IntPtr tail);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Library, EntryPoint = "sqlite3_step", ExactSpelling = true)]
    private static extern int Step(Statement statement);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Library, EntryPoint = "sqlite3_column_text16", ExactSpelling = true)]
    private static extern IntPtr Text(Statement statement, int column);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Library, EntryPoint = "sqlite3_column_int64", ExactSpelling = true)]
    private static extern long Integer(Statement statement, int column);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Library, EntryPoint = "sqlite3_close_v2", ExactSpelling = true)]
    private static extern int Close(IntPtr database);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Library, EntryPoint = "sqlite3_finalize", ExactSpelling = true)]
    private static extern int Finish(IntPtr statement);

    private sealed class Database() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => CodexThreadIndex.Close(this.handle) == 0;
    }

    private sealed class Statement() : SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => Finish(this.handle) == 0;
    }
}
