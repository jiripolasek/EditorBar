// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class OutlineWorker
{
    internal const string ExecutableName = "JPSoftworks.EditorBar.Worker.exe";

    private static readonly Host Default = new();
    private static readonly Host PowerShell = new(PowerShellRuntime.FindPowerShell7);
    private static readonly Host WindowsPowerShell = new(static () => []);

    public static Task<OutlineNode> ParseAsync(
        object document,
        OutlineFormat format,
        string source,
        CancellationToken cancellationToken,
        bool isInitial = false,
        OutlineDialect dialect = OutlineDialect.Automatic,
        int? locatePosition = null)
    {
        if (format.IsSql())
        {
            format = OutlineDialects.ResolveSql(format, source, dialect);
        }
        else if (format.IsCFamily())
        {
            format = OutlineDialects.ResolveHeader(format, dialect);
        }

        return For(format, dialect).ParseAsync(document, format, source, cancellationToken, isInitial, locatePosition);
    }

    // Only the default worker retains document slots.
    public static Task ReleaseAsync(object document, CancellationToken cancellationToken = default) =>
        Default.ReleaseAsync(document, cancellationToken);

    internal static Host For(OutlineFormat format, OutlineDialect dialect = OutlineDialect.Automatic)
    {
        if (!format.IsPowerShell())
        {
            return Default;
        }

        return dialect == OutlineDialect.WindowsPowerShell ? WindowsPowerShell : PowerShell;
    }

    internal sealed class Host : IDisposable
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly Timer _idleTimer;
        private readonly Func<IReadOnlyList<ProcessStartInfo>>? _preferredHosts;
        private Session? _session;

        internal event EventHandler? HostStarted;

        internal bool? UsingPreferredHost => Volatile.Read(ref this._session)?.IsPreferredHost;

        internal Host(Func<IReadOnlyList<ProcessStartInfo>>? preferredHosts = null)
        {
            this._preferredHosts = preferredHosts;
            this._idleTimer = new Timer(_ => this.CloseIdleSession(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public async Task<OutlineNode> ParseAsync(
            object document,
            OutlineFormat format,
            string source,
            CancellationToken cancellationToken,
            bool isInitial = false,
            int? locatePosition = null)
        {
            if (source.Length == 0 || source.Length > OutlineProtocol.MaxCharacters ||
                locatePosition is < 0 || locatePosition > source.Length)
            {
                if (!locatePosition.HasValue)
                {
                    await this.ReleaseAsync(document, cancellationToken).ConfigureAwait(false);
                }

                return new OutlineNode(string.Empty, OutlineKind.Section, default, 0, 0);
            }

            await this._gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int attempt = 0; ; attempt++)
                {
                    bool reuse = this._session != null;
                    if (this._session == null)
                    {
                        this._session = this.StartSession(format);
                        this.HostStarted?.Invoke(this, EventArgs.Empty);
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        return this._session.Parse(document, format, source, isInitial, locatePosition: locatePosition);
                    }
                    catch (Exception ex)
                    {
                        this.CloseSession();
                        if (!reuse || attempt != 0 || ex is not IOException)
                        {
                            throw;
                        }

                        // A worker that died between edits needs a fresh snapshot.
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }
            }
            finally
            {
                this.EndRequest();
            }
        }

        public async Task ReleaseAsync(object document, CancellationToken cancellationToken = default)
        {
            await this._gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                this._session?.Release(document);
            }
            catch (IOException)
            {
                this.CloseSession();
            }
            finally
            {
                this.EndRequest();
            }
        }

        private void EndRequest()
        {
            if (this._session != null)
            {
                this._idleTimer.Change(TimeSpan.FromMinutes(2), Timeout.InfiniteTimeSpan);
            }

            this._gate.Release();
        }

        private void CloseIdleSession()
        {
            if (this._gate.Wait(0))
            {
                try
                {
                    this.CloseSession();
                }
                finally
                {
                    this._gate.Release();
                }
            }
        }

        private void CloseSession()
        {
            var session = this._session;
            this._session = null;
            session?.Dispose();
        }

        private Session StartSession(OutlineFormat format)
        {
            if (this._preferredHosts == null)
            {
                return new Session();
            }

            foreach (var startInfo in this._preferredHosts())
            {
                try
                {
                    return StartVerified(format, startInfo);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or TimeoutException or
                    System.ComponentModel.Win32Exception or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    Debug.WriteLine($"Outline host unavailable: {ex.Message}");
                }
            }

            return StartVerified(format, null);
        }

        private static Session StartVerified(OutlineFormat format, ProcessStartInfo? startInfo)
        {
            var session = new Session(startInfo);
            try
            {
                // Both PowerShell runtimes can take longer to start than to parse a document.
                session.Parse(new object(), format, string.Empty, isInitial: true, timeoutSeconds: 15);
                return session;
            }
            catch
            {
                session.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            this._idleTimer.Dispose();
            this.CloseSession();
            this._gate.Dispose();
        }
    }

    private sealed class Session : IDisposable
    {
        private readonly Process _process;
        private readonly BinaryWriter _input;
        private readonly BinaryReader _output;
        private readonly OutlineDocumentCache _documents = new();

        internal bool IsPreferredHost { get; }

        public Session(ProcessStartInfo? startInfo = null)
        {
            this.IsPreferredHost = startInfo != null;
            var assembly = typeof(OutlineWorker).Assembly;
#if !NET8_0_OR_GREATER
            // The host may shadow-copy the managed assembly without its worker.
            string root = Path.GetDirectoryName(new Uri(assembly.CodeBase).LocalPath)!;
#else
            string root = Path.GetDirectoryName(assembly.Location)!;
#endif
            string directory = Path.Combine(root, "Worker");
            startInfo ??= new ProcessStartInfo(Path.Combine(directory, ExecutableName));
            startInfo.CreateNoWindow = true;
            startInfo.UseShellExecute = false;
            startInfo.WorkingDirectory = directory;
            startInfo.RedirectStandardInput = true;
            startInfo.RedirectStandardOutput = true;
            this._process = Process.Start(startInfo) ?? throw new IOException("Could not start the outline worker.");
            this._input = new BinaryWriter(this._process.StandardInput.BaseStream, Encoding.Unicode);
            this._output = new BinaryReader(new BufferedStream(this._process.StandardOutput.BaseStream));
        }

        public void Dispose()
        {
            this._input.Dispose();
            this._output.Dispose();
            this._process.Dispose();
        }

        public void Release(object document)
        {
            if (this._documents.Remove(document) is { } slot)
            {
                this._input.Write(OutlineProtocol.Release);
                this._input.Write(slot);
                this._input.Flush();
            }
        }

        public OutlineNode Parse(
            object document,
            OutlineFormat format,
            string source,
            bool isInitial,
            int timeoutSeconds = 5,
            int? locatePosition = null)
        {
            // Always drain an in-flight reply, even if Rx has switched to a newer snapshot.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            using var registration = timeout.Token.Register(this.Terminate);
            try
            {
                // Full-document parsers do not need a cached syntax tree or source.
                var (slot, baseline) = format.UsesTreeSitter()
                    ? this._documents.Lookup(document, format, isInitial)
                    : (OutlineProtocol.Uncached, (string?)null);
                if (locatePosition is { } position)
                {
                    // A lookup must never displace or modify either edited document.
                    byte cached = baseline == source ? slot : OutlineProtocol.Uncached;
                    this._input.Write(OutlineProtocol.Locate);
                    this._input.Write(cached);
                    this._input.Write((byte)format);
                    this._input.Write(position);
                    if (cached == OutlineProtocol.Uncached)
                    {
                        this._input.Write(source);
                    }

                    this._input.Flush();
                    return ReadOutline(this._output, source, position);
                }

                var (start, end, replacement) = baseline == null ? (-1, 0, source) : GetChange(baseline, source);
                this._input.Write((byte)format);
                this._input.Write(slot);
                this._input.Write(start);
                this._input.Write(end);
                this._input.Write(replacement);
                this._input.Flush();

                var root = ReadOutline(this._output, source);
                this._documents.Commit(slot, document, format, source, isInitial);
                return root;
            }
            catch (IOException ex) when (timeout.IsCancellationRequested)
            {
                throw new TimeoutException("The outline worker timed out.", ex);
            }
        }

        private void Terminate()
        {
            try
            {
                this._process.Kill();
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // The process may be exiting.
            }
        }

        private static (int Start, int End, string Replacement) GetChange(string before, string after)
        {
            int start = 0;
            int oldEnd = before.Length;
            int newEnd = after.Length;
            while (start < oldEnd && start < newEnd && before[start] == after[start])
            {
                start++;
            }

            while (oldEnd > start && newEnd > start && before[oldEnd - 1] == after[newEnd - 1])
            {
                oldEnd--;
                newEnd--;
            }

            // Keep UTF-16 surrogate pairs together on the wire.
            if (start > 0 && char.IsHighSurrogate(before[start - 1]))
            {
                start--;
            }

            if (oldEnd < before.Length && char.IsLowSurrogate(before[oldEnd]))
            {
                oldEnd++;
                newEnd++;
            }

            return (start, oldEnd, after.Substring(start, newEnd - start));
        }
    }

    internal static OutlineNode ReadOutline(BinaryReader reader, string source, int? locatePosition = null)
    {
        int truncatedAt = reader.ReadInt32();
        int count = reader.ReadInt32();
        if (truncatedAt < -1 || truncatedAt > source.Length || count < 0 || count > OutlineProtocol.MaxNodes)
        {
            throw new InvalidDataException();
        }

        var root = new OutlineNode(string.Empty, OutlineKind.Section, default, 0, source.Length);
        int maxDepth = locatePosition.HasValue ? OutlineProtocol.MaxLocateDepth : OutlineProtocol.MaxDepth;
        var path = new Stack<OutlineNode>();
        path.Push(root);
        for (int i = 0; i < count; i++)
        {
            var kind = (OutlineKind)reader.ReadByte();
            int start = reader.ReadInt32();
            int end = reader.ReadInt32();
            int name = reader.ReadInt32();
            int nameEnd = reader.ReadInt32();

            // The focused YAML window omits earlier siblings, so it carries the original index.
            int ordinal = locatePosition.HasValue && kind == OutlineKind.ArrayItem ? reader.ReadInt32() : -1;
            if ((locatePosition.HasValue && kind == OutlineKind.ArrayItem && (ordinal < 0 || ordinal > source.Length)) ||
                start < 0 || name < start || nameEnd <= name || nameEnd > end || end > source.Length ||
                kind is < OutlineKind.Property or > OutlineKind.Element)
            {
                throw new InvalidDataException();
            }

            while (path.Count > 1 && start >= path.Peek().FullSpan.End)
            {
                path.Pop();
            }

            var parent = path.Peek();
            if (start < parent.FullSpan.Start || end > parent.FullSpan.End || path.Count > maxDepth)
            {
                if (!parent.IsTruncated)
                {
                    foreach (var ancestor in path)
                    {
                        ancestor.IsTruncated = true;
                    }
                }

                continue;
            }

            var span = new AnchorPointTextSpan(name, nameEnd - name);
            string label = kind == OutlineKind.ArrayItem
                ? $"[{(ordinal < 0 ? parent.Children.Count : ordinal)}]"
                : source.Substring(name, Math.Min(256, span.Length));
            var node = new OutlineNode(label, kind, span, start, end)
            {
                IsNameTruncated = kind != OutlineKind.ArrayItem && label.Length < span.Length
            };
            parent.Add(node, locatePosition);
            path.Push(node);
        }

        if (truncatedAt >= 0)
        {
            root.IsTruncated = true;
            foreach (var ancestor in root.PathAt(truncatedAt))
            {
                ancestor.IsTruncated = true;
            }
        }

        return root;
    }
}
