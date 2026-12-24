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

            return Observe(
                initial,
                () => new FileSystemWatcher(initial.GitDirectory, "HEAD") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite },
                Scheduler.Default);
        }).SubscribeOn(TaskPoolScheduler.Default);

    internal static IObservable<GitRepository?> Observe(
        GitRepository initial,
        Func<FileSystemWatcher> createWatcher,
        IScheduler scheduler) =>
        Observable.Using(
            createWatcher,
            watcher => Observable.Create<Unit>(observer =>
            {
                // A rename can arrive while Throttle is scheduling the initial refresh.
                var changes = Observer.Synchronize(observer, preventReentrancy: true);
                void Changed(object? sender, EventArgs args) => changes.OnNext(Unit.Default);

                watcher.Changed += Changed;
                watcher.Created += Changed;
                watcher.Deleted += Changed;
                watcher.Renamed += Changed;
                watcher.Error += Changed;
                watcher.EnableRaisingEvents = true;

                // Catch a checkout between the initial read and enabling the watcher.
                changes.OnNext(Unit.Default);
                return System.Reactive.Disposables.Disposable.Empty;
            }))
            .Catch<Unit, Exception>(ex => ex is IOException or UnauthorizedAccessException or ArgumentException
                ? Observable.Empty<Unit>()
                : Observable.Throw<Unit>(ex))
            .Throttle(TimeSpan.FromMilliseconds(100), scheduler)
            .Select(_ => GitRepository.Find(initial.FilePath))
            .StartWith(initial)
            .DistinctUntilChanged(repository => (repository?.Root, repository?.Revision));
}
