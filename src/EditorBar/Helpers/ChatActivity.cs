// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Activity = JPSoftworks.EditorBar.Helpers.WorktreeChat.Activity;

namespace JPSoftworks.EditorBar.Helpers;

internal static class ChatActivity
{
    internal static Activity Codex(string? status, DateTimeOffset last, string? path)
    {
        if (status != "inProgress")
        {
            return status switch
            {
                "completed" => Activity.Finished,
                "failed" => Activity.Failed,
                "interrupted" => Activity.Interrupted,
                _ => Activity.Unknown,
            };
        }

        var state = Running(last);
        if (path != null)
        {
            WorktreeChats.TryRead(() =>
            {
                var pending = new HashSet<string>();
                foreach (var entry in Tail(path))
                {
                    if (entry["payload"] is not JObject payload)
                    {
                        continue;
                    }

                    var type = (string?)payload["type"];
                    if ((string?)entry["type"] == "event_msg" && type == "task_started")
                    {
                        pending.Clear();
                    }
                    else if ((string?)entry["type"] == "response_item" && (string?)payload["call_id"] is { Length: > 0 } id)
                    {
                        if (type == "function_call" && (string?)payload["name"] is "request_user_input" or "request_permissions")
                        {
                            pending.Add(id);
                        }
                        else if (type == "function_call_output")
                        {
                            pending.Remove(id);
                        }
                    }
                }

                if (pending.Count > 0)
                {
                    state = Activity.Waiting;
                }
            });
        }

        return state;
    }

    internal static void Claude(WorktreeChat chat, JObject session)
    {
        var updated = (long?)session["lastActivityAt"];
        if (updated is > 0 and <= 253402300799999)
        {
            chat.Updated = DateTimeOffset.FromUnixTimeMilliseconds(updated.Value);
        }

        var user = (long?)session["latestUserFrameAt"];
        var edge = (long?)session["lastTurnEdgeAt"];
        if ((bool?)session["interruptedAwaitingPerson"] == true)
        {
            chat.State = Activity.Waiting;
        }
        else if (user > 0 && user <= edge && (long?)session["completedTurns"] > 0)
        {
            chat.State = Activity.Finished;
        }
        else if (user > (edge ?? 0))
        {
            chat.State = Running(chat.Updated);
        }
    }

    internal static void Copilot(WorktreeChat chat, string path)
    {
        var pending = new HashSet<string>();
        var state = Activity.Unknown;
        var finalMessage = false;
        DateTimeOffset last = default;
        foreach (var entry in Tail(path))
        {
            var data = entry["data"] as JObject;
            var id = (string?)data?["requestId"];
            switch ((string?)entry["type"])
            {
                case "user.message":
                case "assistant.turn_start":
                    pending.Clear();
                    finalMessage = false;
                    state = Activity.Working;
                    break;
                case "user_input.requested":
                case "permission.requested":
                    if (!string.IsNullOrEmpty(id))
                    {
                        pending.Add(id!);
                    }

                    break;
                case "user_input.completed":
                case "permission.completed":
                    if (id != null)
                    {
                        pending.Remove(id);
                    }

                    state = Activity.Working;
                    break;
                case "tool.execution_start":
                case "tool.execution_complete":
                    finalMessage = false;
                    state = Activity.Working;
                    break;
                case "assistant.message":
                    finalMessage = data != null && data["toolRequests"] is not JArray { Count: > 0 };
                    state = Activity.Working;
                    break;
                case "assistant.turn_end":
                    if (finalMessage)
                    {
                        state = Activity.Finished;
                        pending.Clear();
                    }

                    break;
                case "abort":
                case "session.error":
                    state = (string?)entry["type"] == "abort" ? Activity.Interrupted : Activity.Failed;
                    pending.Clear();
                    finalMessage = false;
                    break;
                case "session.shutdown":
                    pending.Clear();
                    if (state == Activity.Working)
                    {
                        state = Activity.Unknown;
                    }

                    break;
                default:
                    continue;
            }

            last = (DateTimeOffset?)entry["timestamp"] ?? default;
        }

        if (last > chat.Updated)
        {
            chat.Updated = last;
        }

        chat.State = pending.Count > 0 ? Activity.Waiting : state == Activity.Working ? Running(last) : state;
    }

    private static Activity Running(DateTimeOffset last)
    {
        var age = DateTimeOffset.UtcNow - last;
        return age >= TimeSpan.Zero && age <= TimeSpan.FromMinutes(5) ? Activity.Working : Activity.Unknown;
    }

    private static IEnumerable<JObject> Tail(string path)
    {
        const int limit = 64 * 1024;
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = file.Length;
        using var stream = new StreamReader(file);
        if (length > limit)
        {
            file.Seek(-limit, SeekOrigin.End);
            stream.ReadLine();
        }

        while (stream.ReadLine() is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                using var reader = new JsonTextReader(new StringReader(line)) { MaxDepth = 64, DateParseHandling = DateParseHandling.DateTimeOffset };
                yield return JObject.Load(reader);
            }
        }
    }
}
