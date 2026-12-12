// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using Community.VisualStudio.Toolkit;
using JPSoftworks.EditorBar.Configuration.VisualStudio;

namespace JPSoftworks.EditorBar.Services;

internal static class RatingService
{
    /// <summary>
    /// Defines number of time the extension is used before the rating prompt is shown (usage is incremented on successful
    /// usage, only once per session).
    /// </summary>
    private const int UsagesBeforeRatingPrompt = 6;

    public static void RegisterSuccessfulUsage()
    {
        var prompt = new RatingPrompt("jiripolasek.EditorBar", Vsix.Name, new RatingConfig(), UsagesBeforeRatingPrompt);
        prompt.RegisterSuccessfulUsage();
    }

    private sealed class RatingConfig : IRatingConfig
    {
        private int _baseline = ConfigurationHost.Current.State.RatingRequests;

        public int RatingRequests { get; set; } = ConfigurationHost.Current.State.RatingRequests;

        public async Task SaveAsync()
        {
            var requested = this.RatingRequests;
            var baseline = this._baseline;
            var saved = await ConfigurationHost.Service.UpdateApplicationStateAsync(state =>
                state with
                {
                    RatingRequests = requested == baseline + 1 && state.RatingRequests >= 0
                        ? checked(state.RatingRequests + 1)
                        : state.RatingRequests == baseline ? requested : state.RatingRequests,
                });
            this.RatingRequests = this._baseline = saved.Configuration.State.RatingRequests;
        }
    }
}
