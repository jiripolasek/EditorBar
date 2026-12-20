// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Linq;

namespace JPSoftworks.EditorBar.Helpers;

internal static class GitBranchMonitor
{
    internal static IObservable<GitRepository?> Observe(string filePath) =>
        Observable.Defer(() =>
        {
            var initial = GitRepository.Find(filePath);
            if (initial == null)
            {
                return Observable.Return<GitRepository?>(null);
            }

            return WatchHead(initial.GitDirectory)
                .Throttle(TimeSpan.FromMilliseconds(100))
                .Select(_ => GitRepository.Find(filePath))
                .StartWith(initial)
                .DistinctUntilChanged(repository => (repository?.Root, repository?.Revision));
        }).SubscribeOn(TaskPoolScheduler.Default);

    private static IObservable<Unit> WatchHead(string directory) =>
        Observable.Using(
            () => new FileSystemWatcher(directory, "HEAD") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite },
            watcher => Observable.Create<Unit>(observer =>
            {
                void Changed(object sender, FileSystemEventArgs args) => observer.OnNext(Unit.Default);

                watcher.Changed += Changed;
                watcher.Created += Changed;
                watcher.Deleted += Changed;
                watcher.Renamed += Changed;
                watcher.Error += (_, _) => observer.OnNext(Unit.Default);
                watcher.EnableRaisingEvents = true;

                // Catch a checkout between the initial read and enabling the watcher.
                observer.OnNext(Unit.Default);
                return System.Reactive.Disposables.Disposable.Empty;
            }))
            .Catch<Unit, Exception>(ex => ex is IOException or UnauthorizedAccessException or ArgumentException
                ? Observable.Empty<Unit>()
                : Observable.Throw<Unit>(ex));
}
