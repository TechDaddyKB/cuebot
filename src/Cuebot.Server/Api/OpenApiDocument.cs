using System.Text.Json.Nodes;

namespace Cuebot.Server.Api;

/// <summary>The OpenAPI 3.1 description of <c>/api/v1</c>, built by hand to match <see cref="ApiServer"/>'s routes.</summary>
public static class OpenApiDocument
{
    private const string Enabled = "enabled";
    private const string TypeObject = "object";
    private const string TypeString = "string";
    private const string KeyDescription = "description";
    private const string KeyCommand = "command";
    private const string KeyAction = "action";
    private const string KeyValue = "value";
    private const string SchemaError = "Error";
    private const string KeyState = "state";
    private const string KeyAdditionalProperties = "additionalProperties";
    private const string KeyChoices = "choices";
    private const string KeyTimer = "timer";
    private const string KeyQueue = "queue";
    private const string KeyRevision = "revision";

    public static JsonObject Build(string serverUrl, string version)
    {
        var paths = new JsonObject
        {
            ["/status"] = new JsonObject { ["get"] = Op("getStatus", "System", "App version, platform connections, servers and counts", responses: Ok(Ref("Status"))) },
            ["/openapi.json"] = new JsonObject { ["get"] = Op("getOpenApi", "System", "This document", responses: Ok(new JsonObject { ["type"] = TypeObject })) },
            ["/actions"] = new JsonObject
            {
                ["get"] = Op("listActions", "Actions", "Action summaries", [Query("group", "Only this group"), Query("search", "Name or group contains")],
                    responses: Ok(Obj(("actions", Arr(Ref("ActionSummary"))), ("count", Int()), (KeyRevision, Int())))),
                ["post"] = Op("createAction", "Actions", "Create an action (validated against the trigger and sub-action catalogue)",
                    body: Ref("Action"), responses: Responses(("201", "Created", Saved(KeyAction, "Action")), Bad(), Err("409", "An action with this id exists"))),
            },
            ["/actions/{id}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Action id or name")),
                ["get"] = Op("getAction", "Actions", "The full action: triggers and sub-actions (with branches)", responses: Responses(("200", "OK", Ref("Action")), NotFound())),
                ["put"] = Op("replaceAction", "Actions", "Replace the action (the id in the path wins)", body: Ref("Action"),
                    responses: Responses(("200", "OK", Saved(KeyAction, "Action")), Bad(), NotFound())),
                ["patch"] = Op("patchAction", "Actions", "Change only the given top-level fields (e.g. {\"name\": ...} or {\"subActions\": [...]})",
                    body: new JsonObject { ["type"] = TypeObject }, responses: Responses(("200", "OK", Saved(KeyAction, "Action")), Bad(), NotFound())),
                ["delete"] = Op("deleteAction", "Actions", "Delete the action", responses: Responses(("200", "Deleted", Ref("Deleted")), NotFound())),
            },
            ["/actions/{id}/run"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Action id or name")),
                ["post"] = Op("runAction", "Actions", "Run the action. Without wait it is queued (202); with wait the response has the run result",
                    body: Obj(("args", new JsonObject { ["type"] = TypeObject, [KeyDescription] = "Arguments, available as %name% in the sub-actions" }),
                        ("wait", Bool()), ("timeoutSeconds", Num())),
                    responses: Responses(("202", "Queued", Ref("RunResult")), ("200", "Finished (wait)", Ref("RunResult")), NotFound(), Err("409", "The action is disabled"))),
            },
            ["/actions/{id}/enable"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Action id or name")),
                ["post"] = Op("enableAction", "Actions", "Enable the action", responses: Responses(("200", "OK", Ref("ActionSummary")), NotFound())),
            },
            ["/actions/{id}/disable"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Action id or name")),
                ["post"] = Op("disableAction", "Actions", "Disable the action", responses: Responses(("200", "OK", Ref("ActionSummary")), NotFound())),
            },
            ["/triggers"] = new JsonObject
            {
                ["get"] = Op("listTriggers", "Catalogue", "Trigger types", [Query("category", "Exact category"), Query("search", "Words in type id, name or category")],
                    responses: Ok(Obj(("triggers", Arr(Ref("TriggerType"))), ("count", Int()), ("categories", Arr(Str()))))),
            },
            ["/triggers/{type}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam("type", "Trigger type id")),
                ["get"] = Op("describeTrigger", "Catalogue", "One trigger type with its settings JSON Schema", responses: Responses(("200", "OK", Ref("TriggerType")), NotFound())),
            },
            ["/subactions"] = new JsonObject
            {
                ["get"] = Op("listSubActions", "Catalogue", "Sub-action types", [Query("category", "Exact category"), Query("search", "Words in type id, name or category")],
                    responses: Ok(Obj(("subActions", Arr(Ref("SubActionType"))), ("count", Int()), ("categories", Arr(Str()))))),
            },
            ["/subactions/{type}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam("type", "Sub-action type id")),
                ["get"] = Op("describeSubAction", "Catalogue", "One sub-action type with its parameters JSON Schema", responses: Responses(("200", "OK", Ref("SubActionType")), NotFound())),
            },
            ["/scriptfunctions"] = new JsonObject
            {
                ["get"] = Op("listScriptFunctions", "Catalogue", "Functions callable from C#/Python code sub-actions", [Query("search", "Name or description contains")],
                    responses: Ok(Obj(("functions", Arr(Obj(("name", Str()), (KeyDescription, Str()), ("parameters", Arr(Str()))))), ("count", Int())))),
            },
            ["/commands"] = new JsonObject
            {
                ["get"] = Op("listCommands", "Commands", "All chat commands", responses: Ok(Obj(("commands", Arr(Ref("Command"))), ("count", Int())))),
                ["post"] = Op("createCommand", "Commands", "Create a chat command. Link it to an action with a 'command.triggered' trigger",
                    body: Ref("Command"), responses: Responses(("201", "Created", Saved(KeyCommand, "Command")), Bad(), Err("409", "A command with this id exists"))),
            },
            ["/commands/{id}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Command id or name")),
                ["get"] = Op("getCommand", "Commands", "The command and the actions it runs (linkedActions)", responses: Responses(("200", "OK", Ref("Command")), NotFound())),
                ["put"] = Op("replaceCommand", "Commands", "Replace the command", body: Ref("Command"), responses: Responses(("200", "OK", Saved(KeyCommand, "Command")), Bad(), NotFound())),
                ["patch"] = Op("patchCommand", "Commands", "Change only the given fields", body: new JsonObject { ["type"] = TypeObject },
                    responses: Responses(("200", "OK", Saved(KeyCommand, "Command")), Bad(), NotFound())),
                ["delete"] = Op("deleteCommand", "Commands", "Delete the command", responses: Responses(("200", "Deleted", Ref("Deleted")), NotFound())),
            },
            ["/timers"] = new JsonObject
            {
                ["get"] = Op("listTimers", "Timers", "Timers with their runtime state", responses: Ok(Obj(("timers", Arr(Ref("Timer"))), ("count", Int())))),
                ["post"] = Op("createTimer", "Timers", "Create a timer. Actions run from it with a 'core.timer' trigger", body: Ref("Timer"),
                    responses: Responses(("201", "Created", Obj((KeyTimer, Ref("Timer")), ("hint", Str()))), Bad(), Err("409", "A timer with this id exists"))),
            },
            ["/timers/{id}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Timer id or name")),
                ["get"] = Op("getTimer", "Timers", "One timer", responses: Responses(("200", "OK", Ref("Timer")), NotFound())),
                ["put"] = Op("replaceTimer", "Timers", "Replace the timer", body: Ref("Timer"), responses: Responses(("200", "OK", Obj((KeyTimer, Ref("Timer")))), Bad(), NotFound())),
                ["patch"] = Op("patchTimer", "Timers", "Change only the given fields", body: new JsonObject { ["type"] = TypeObject },
                    responses: Responses(("200", "OK", Obj((KeyTimer, Ref("Timer")))), Bad(), NotFound())),
                ["delete"] = Op("deleteTimer", "Timers", "Delete the timer", responses: Responses(("200", "Deleted", Ref("Deleted")), NotFound())),
            },
            ["/timers/{id}/state"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Timer id or name")),
                ["post"] = Op("setTimerState", "Timers", "Runtime enable/disable or interval change (not saved, like the 'Set timer state' sub-action)",
                    body: Obj((Enabled, Bool()), ("intervalSeconds", Int())), responses: Responses(("200", "OK", Ref("Timer")), Bad(), NotFound())),
            },
            ["/globals"] = new JsonObject
            {
                ["get"] = Op("listGlobals", "Globals", "Global variables (~name~)", [Query("persisted", "true: persisted only, false: temporary only", Bool())],
                    responses: Ok(Obj(("variables", Arr(Ref("GlobalVariable"))), ("count", Int())))),
            },
            ["/globals/{name}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam("name", "Variable name")),
                ["get"] = Op("getGlobal", "Globals", "One global variable", responses: Responses(("200", "OK", Ref("GlobalVariable")), NotFound())),
                ["put"] = Op("setGlobal", "Globals", "Create or change a global variable", body: Obj((KeyValue, new JsonObject { [KeyDescription] = "string, number, boolean or null" }), ("persisted", Bool())),
                    responses: Responses(("200", "OK", Ref("GlobalVariable")), Bad())),
                ["delete"] = Op("deleteGlobal", "Globals", "Delete a global variable", responses: Responses(("200", "Deleted", Ref("Deleted")), NotFound())),
            },
            ["/history"] = new JsonObject
            {
                ["get"] = Op("getHistory", "Runs", "Recent and pending action runs, newest first",
                    [Query("limit", "Maximum runs (default 50)", Int()), Query(KeyAction, "Only this action (id or name)"), Query("includeArgs", "Include the arguments", Bool())],
                    responses: Ok(Obj(("runs", Arr(Ref("Run"))), ("count", Int())))),
            },
            ["/media"] = new JsonObject
            {
                ["get"] = Op("getMedia", "Media requests", "Media requests: what plays, the queue, open, paused, volume",
                    responses: Ok(new JsonObject { ["type"] = TypeObject })),
            },
            ["/media/requests"] = new JsonObject
            {
                ["post"] = Op("addMediaRequest", "Media requests", "Add a YouTube video to the queue (free); 400 with the reason when refused",
                    body: Obj(("link", Str("YouTube link or video id")), ("user", Str("Who it is for (default API)"))),
                    responses: Responses(("200", "Added", new JsonObject { ["type"] = TypeObject }), Bad())),
            },
            ["/media/requests/{id}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Request id")),
                ["delete"] = Op("removeMediaRequest", "Media requests", "Remove a waiting request (refunded)",
                    responses: Responses(("200", "Removed", new JsonObject { ["type"] = TypeObject }), NotFound())),
            },
            ["/media/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam(KeyCommand, "skip, pause, resume, clear (refunds the queue), open or close requests")),
                ["post"] = Op("controlMedia", "Media requests", "Control media requests", responses: Responses(("200", "OK", new JsonObject { ["type"] = TypeObject }), NotFound())),
            },
            ["/giveaway"] = new JsonObject
            {
                ["get"] = Op("getGiveaway", "Giveaways", "The current (or last) giveaway", responses: Ok(Obj(("giveaway", Ref("Giveaway"))))),
                ["post"] = Op("openGiveaway", "Giveaways", "Open a giveaway entered with a chat command on every platform; tickets can cost Cuebot points",
                    body: Obj(("title", Str()), (KeyCommand, Str()), ("ticketCost", Int()), ("maxTickets", Int()), ("currency", Str()),
                        ("subscriberLuck", new JsonObject { ["type"] = "number" }), ("subscribersOnly", Bool()), ("seconds", Int()), ("winners", Int())),
                    responses: Responses(("200", "Opened", Ref("Giveaway")), Bad(), Err("409", "A giveaway is still running"))),
            },
            ["/giveaway/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam(KeyCommand, "close, draw, redraw (one more winner) or cancel (refunds tickets)")),
                ["post"] = Op("controlGiveaway", "Giveaways", "Close entries, draw winners or cancel", responses: Responses(("200", "OK", Ref("Giveaway")), NotFound())),
            },
            ["/store"] = new JsonObject
            {
                ["get"] = Op("getStore", "Store", "The points store: redeem command, items, pending redemptions and the latest finished ones",
                    responses: Ok(Obj((KeyCommand, Str()), ("items", Arr(new JsonObject { ["type"] = TypeObject })),
                        ("pending", Arr(new JsonObject { ["type"] = TypeObject })), ("history", Arr(new JsonObject { ["type"] = TypeObject }))))),
            },
            ["/store/redemptions/{id}/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Redemption id"), PathParam(KeyCommand, "approve or reject (refunds the points)")),
                ["post"] = Op("reviewRedemption", "Store", "Approve or reject a pending store redemption", responses: Responses(("200", "OK", new JsonObject { ["type"] = TypeObject }), NotFound())),
            },
            ["/portal/changes"] = new JsonObject
            {
                ["get"] = Op("getPortalChanges", "Mod portal", "Mods' changes waiting for the streamer's OK, the oldest first",
                    responses: Ok(Obj(("changes", Arr(Obj(("id", Str()), ("member", Str()), ("area", Str()), ("kind", Str()), ("target", Str()),
                        ("summary", Str()), ("at", Int()), ("expires", Int())))), (KeyRevision, Int())))),
            },
            ["/portal/changes/{id}/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Change id"), PathParam(KeyCommand, "approve or reject")),
                ["post"] = Op("decidePortalChange", "Mod portal",
                    "Approve or reject a pending mod change. result: applied, rejected, conflict (it changed since the mod asked; nothing was applied, approve with force to use the mod's version) or notPending",
                    body: Obj(("force", Bool("Approve even when the thing changed since the mod asked"))),
                    responses: Responses(("200", "OK", Obj(("result", Str()), ("changes", Arr(new JsonObject { ["type"] = TypeObject })), (KeyRevision, Int()))), NotFound())),
            },
            ["/profiles"] = new JsonObject
            {
                ["get"] = Op("getProfiles", "Profiles", "The streamer profiles (personas): the open one, every profile, the platforms that are live, and whether a switch is under way",
                    responses: Ok(Obj(("current", Ref("Profile")), ("profiles", Arr(Ref("Profile"))), ("live", Arr(Str())), ("switching", Bool()), (KeyRevision, Int())))),
            },
            ["/profiles/{id}/activate"] = new JsonObject
            {
                ["parameters"] = new JsonArray(IdParam("Profile id or name")),
                ["post"] = Op("activateProfile", "Profiles",
                    "Switch to this profile. Cuebot runs the Profile stopping actions, then restarts on it, so the connection drops soon after the answer. result: switching or alreadyOpen",
                    body: Obj(("force", Bool("Switch even while a stream is live"))),
                    responses: Responses(("200", "OK", Obj(("result", Str()))), NotFound(), Err("409", "A stream is live (send force) or a switch is already under way"))),
            },
            ["/polls"] = new JsonObject
            {
                ["get"] = Op("getPolls", "Polls", "The latest poll and prediction from each source (twitch, youtube, cuebot) and Cuebot's vote and bet commands",
                    responses: Ok(Obj(("polls", Arr(Ref("Poll"))), ("voteCommand", Str()), ("betCommand", Str())))),
                ["post"] = Op("startChatPoll", "Polls", "Start a Cuebot chat poll, voted with the vote command on every platform (duration 0: until ended)",
                    body: Obj(("title", Str()), (KeyChoices, Arr(Str())), ("duration", Int())),
                    responses: Responses(("200", "Started", Ref("Poll")), Bad(), Err("409", "A chat poll is already running"))),
            },
            ["/polls/end"] = new JsonObject
            {
                ["post"] = Op("endChatPoll", "Polls", "End the running Cuebot chat poll", responses: Responses(("200", "Ended", Ref("Poll")), NotFound())),
            },
            ["/predictions"] = new JsonObject
            {
                ["post"] = Op("startChatPrediction", "Polls", "Start a Cuebot prediction: viewers bet Cuebot points with the bet command (window 0: until locked)",
                    body: Obj(("title", Str()), ("outcomes", Arr(Str())), ("window", Int()), ("currency", Str())),
                    responses: Responses(("200", "Started", Ref("Poll")), Bad(), Err("409", "A prediction is still open, or points are not available"))),
            },
            ["/predictions/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam(KeyCommand, "lock, resolve (body {winner: number from 1 or title}) or cancel (refunds every bet)")),
                ["post"] = Op("controlChatPrediction", "Polls", "Lock, resolve or cancel the Cuebot prediction", body: Obj(("winner", Str())),
                    responses: Responses(("200", "OK", Ref("Poll")), Bad(), NotFound())),
            },
            ["/speech"] = new JsonObject
            {
                ["get"] = Op("getSpeech", "Speech", "Cuebot speech's state", responses: Responses(("200", "OK", SpeechState()), Err("503", "Speech is not available"))),
            },
            ["/speech/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam(KeyCommand, "next, pause, resume or skip")),
                ["post"] = Op("controlSpeech", "Speech",
                    "Control the speech queue. next stops the text playing and, while the queue is paused, lets exactly one waiting text play: pause, then call next to step through the queue one text at a time",
                    responses: Responses(("200", "OK", SpeechState()), NotFound(), Err("503", "Speech is not available"))),
            },
            ["/alerts"] = new JsonObject
            {
                ["get"] = Op("getAlerts", "Overlays", "Whether overlay alert queues are paused or muted",
                    responses: Responses(("200", "OK", Obj(("paused", Bool()), ("muted", Bool()))), Err("503", "Overlays are not available"))),
            },
            ["/alerts/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam(KeyCommand, "pause, resume, skip, mute or unmute")),
                ["post"] = Op("controlAlerts", "Overlays", "Pause, resume, skip or mute the alert queue on every overlay page",
                    responses: Responses(("200", "OK", Obj(("paused", Bool()), ("muted", Bool()))), NotFound(), Err("503", "Overlays are not available"))),
            },
            ["/chat"] = new JsonObject
            {
                ["get"] = Op("getChat", "Chat", "Recent combined chat messages (with deleted flags), activity feed and moderation seen",
                    [Query("limit", "Maximum items (default 50)", Int()), Query("platform", "Only this platform")],
                    responses: Ok(Obj(("messages", Arr(ChatMessage())), ("feed", Arr(new JsonObject { ["type"] = TypeObject })),
                        ("moderation", Arr(new JsonObject { ["type"] = TypeObject })),
                        ("platforms", Arr(Str())), ("sendablePlatforms", Arr(Str())), ("botPlatforms", Arr(Str())), ("capabilitiesRevision", Int())))),
                ["post"] = Op("sendChat", "Chat", "Send a chat message (platform: Twitch, YouTube, Kick... or All)", body: Obj(("message", Str()), ("platform", Str())),
                    responses: Responses(("200", "Sent", Obj(("sent", Bool()), ("platforms", Arr(Str())))), Bad(), Err("409", "No platform could send"))),
            },
            ["/chat/send"] = new JsonObject
            {
                ["post"] = Op("sendChatAs", "Chat", "Send a chat message as the broadcaster or the bot account",
                    body: Obj(("text", Str()), ("platform", Str()), ("as", Enum("default", "broadcaster", "bot"))),
                    responses: Responses(("200", "Sent", Obj(("sent", Bool()), ("platforms", Arr(Str())), ("as", Str()))), Bad(),
                        Err("409", "No platform could send, or no bot account is signed in there"))),
            },
            ["/chat/capabilities"] = new JsonObject
            {
                ["get"] = Op("getChatCapabilities", "Chat", "What each moderation tool does on each chat platform, and the timeout lengths it really applies",
                    [Query("platform", "Only this platform")],
                    responses: Ok(Obj((KeyRevision, Int()), ("platforms", Arr(Obj(("platform", Str()), ("canSend", Bool()), ("canSendAsBot", Bool()),
                        ("actions", Arr(Obj((KeyAction, Str()), ("label", Str()), (KeyState, Enum("works", "closest", "onWebsite", "notAvailable")),
                            ("canRun", Bool()), ("note", Str()), ("minDurationSeconds", Int()), ("maxDurationSeconds", Int()), ("durationUnitSeconds", Int()),
                            ("maxReasonLength", Int()), ("quotaCost", Int()), ("websiteUrl", Str())))),
                        ("timeoutPresets", Arr(Obj(("requestedSeconds", Int()), ("appliedSeconds", Int()), ("note", Str())))))))))),
            },
            ["/chat/moderate"] = new JsonObject
            {
                ["post"] = Op("moderateChat", "Chat", "Delete, time out, ban, unban or warn as the streamer; the answer says what happened",
                    body: Obj(("platform", Str()), (KeyAction, Str()), ("messageId", Str()), ("userId", Str()), ("userName", Str()),
                        ("durationSeconds", Int()), ("reason", Str()), (Enabled, Bool()), (KeyValue, Int())),
                    responses: Responses(("200", "Done, failed or skipped (see result)", Obj(("ok", Bool()), ("result", Enum("ok", "failed", "skipped")),
                        ("message", Str()), ("appliedDurationSeconds", Int()), ("websiteUrl", Str()), ("entry", new JsonObject { ["type"] = TypeObject }))),
                        Bad(), Err("409", "That message cannot be deleted"))),
            },
            ["/chat/modlog"] = new JsonObject
            {
                ["get"] = Op("getModLog", "Chat", "The mod log, newest first: everything, or about one account",
                    [Query("target", "A user id: only rows about this account"), Query("platform", "Only this platform"), Query("limit", "Maximum rows (default 100)", Int())],
                    responses: Ok(Obj(("entries", Arr(new JsonObject { ["type"] = TypeObject }))))),
            },
            ["/dashboard"] = new JsonObject
            {
                ["get"] = Op("getDashboard", "Companion", "One snapshot for companion apps: connections, stream totals, subathon timers and goals, top spenders and the latest activity",
                    responses: Ok(Obj(("instanceId", Str()), ("version", Str()), (KeyRevision, Int()), ("connections", Arr(new JsonObject { ["type"] = TypeObject })),
                        ("totals", new JsonObject { ["type"] = TypeObject }), ("subathon", Obj(("timers", Arr(new JsonObject { ["type"] = TypeObject })), ("goals", Arr(new JsonObject { ["type"] = TypeObject })))),
                        ("topSpenders", new JsonObject { ["type"] = TypeObject }), ("feed", Arr(new JsonObject { ["type"] = TypeObject }))))),
            },
            ["/spenders"] = new JsonObject
            {
                ["get"] = Op("getSpenders", "Companion", "The top spenders since a day, or from one day to another (calendar days on Cuebot's computer, both included)",
                    [Query("from", "The first day, as YYYY-MM-DD", required: true), Query("to", "The last day, as YYYY-MM-DD (leave out: until now)"), Query("limit", "Maximum people per list (default 10)", Int())],
                    responses: Responses(("200", "OK", Obj(("currency", Str()), ("from", Str()), ("to", Str()), ("platforms", new JsonObject { ["type"] = TypeObject }))), Bad())),
            },
            ["/decks"] = new JsonObject
            {
                ["get"] = Op("listDecks", "Companion", "Your Cuebot Decks with their grid size and page count (the decks themselves are on the HTTP server at /deck/{id})",
                    responses: Ok(Obj((KeyRevision, Int()), ("decks", Arr(Obj(("id", Str()), ("name", Str()), (Enabled, Bool()), ("rows", Int()), ("columns", Int()), ("pageCount", Int()))))))),
            },
            ["/subathon/{timer}/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam(KeyTimer, "Timer id or name"),
                    PathParam(KeyCommand, "start, pause, resume, toggle, reset, time ({\"add\": seconds} or {\"set\": seconds}) or multiplier ({\"value\": 2})")),
                ["post"] = Op("controlSubathon", "Companion", "Control a subathon timer; answers with every timer and goal",
                    body: Obj(("add", Num()), ("set", Num()), (KeyValue, Num())),
                    responses: Responses(("200", "OK", Obj(("timers", Arr(new JsonObject { ["type"] = TypeObject })), ("goals", Arr(new JsonObject { ["type"] = TypeObject })))), Bad(), NotFound())),
            },
            ["/goals/{goal}/{command}"] = new JsonObject
            {
                ["parameters"] = new JsonArray(PathParam("goal", "Goal id or name"),
                    PathParam(KeyCommand, "points ({\"add\": n} or {\"set\": n}), multiplier ({\"value\": 2}) or reset")),
                ["post"] = Op("controlGoal", "Companion", "Change a points goal; answers with every timer and goal",
                    body: Obj(("add", Num()), ("set", Num()), (KeyValue, Num())),
                    responses: Responses(("200", "OK", Obj(("timers", Arr(new JsonObject { ["type"] = TypeObject })), ("goals", Arr(new JsonObject { ["type"] = TypeObject })))), Bad(), NotFound())),
            },
            ["/import/preview"] = new JsonObject
            {
                ["post"] = Op("previewImport", "Import/export", "What an import would add or overwrite; changes nothing", body: Obj(("data", Str())),
                    responses: Responses(("200", "OK", Ref("ImportPlan")), Bad())),
            },
            ["/import/apply"] = new JsonObject
            {
                ["post"] = Op("applyImport", "Import/export", "Import a Cuebot bundle (CUEBOT1:...) or a Streamer.bot export. Nothing in it is run, and what could start by itself comes in switched off",
                    body: Obj(("data", Str()), ("mode", Enum("overwrite", "addAsNew", "skip")),
                        ("items", Arr(Obj(("kind", Enum(KeyAction, KeyQueue, KeyCommand, KeyTimer, "global")), ("name", Str()), ("sourceId", Str()), ("include", Bool()), ("mode", Enum("overwrite", "addAsNew", "skip")), ("enable", Bool())))),
                        ("enable", Bool()), ("continueWithoutBackup", Bool()),
                        ("mappings", Arr(Obj(("kind", Str()), (KeyValue, Str()), ("connection", Str()), ("canvas", Str()), ("to", Str()))))),
                    responses: Responses(("200", "Imported", Obj(("summary", Str()), ("added", Int()), ("overwritten", Int()), ("skipped", Int()), ("renamed", Arr(Str())),
                        ("backup", Str()), ("switchedOff", Arr(Obj(("kind", Str()), ("id", Str()), ("name", Str()), ("wasOn", Bool()), ("needsReview", Bool()), ("reviewReason", Str()), ("unresolved", Arr(Str()))))),
                        ("unresolved", Arr(Obj(("id", Str()), ("name", Str()), ("needs", Arr(Ref("ImportDependency")))))))),
                        Bad(), ("409", "The backup before the import failed, or another profile is being opened; nothing was imported", Ref(SchemaError)))),
            },
            ["/export"] = new JsonObject
            {
                ["get"] = Op("export", "Import/export", "A Cuebot import string for the named items (comma separated ids or names)",
                    [Query("actions", "Actions"), Query("commands", "Commands"), Query("timers", "Timers"), Query("globals", "Global variables"),
                        Query("includeDependencies", "Include referenced actions, queues... (default true)", Bool()), Query("name", "Bundle name")],
                    responses: Responses(("200", "OK", Obj(("data", Str()), ("actions", Int()), ("commands", Int()), ("timers", Int()), ("globals", Int()), ("queues", Int()))), Bad(), NotFound())),
            },
            ["/events"] = new JsonObject
            {
                ["get"] = new JsonObject
                {
                    ["operationId"] = "events",
                    ["tags"] = new JsonArray("Events"),
                    ["summary"] = "Server-Sent Events: every Cuebot event ('event:' is its type, e.g. twitch.chatMessage) plus action.runCompleted; chat.received, chat.moderated and chat.modLog when types names them",
                    ["parameters"] = new JsonArray(Query("types", "Comma separated event types; a trailing * matches a prefix (twitch.*)")),
                    ["responses"] = new JsonObject
                    {
                        ["200"] = new JsonObject
                        {
                            [KeyDescription] = "text/event-stream; data is {type, time, args}",
                            ["content"] = new JsonObject { ["text/event-stream"] = new JsonObject { ["schema"] = Str() } },
                        },
                        ["401"] = ErrorResponse("Missing or wrong token"),
                        ["429"] = ErrorResponse("Too many open event streams"),
                    },
                },
            },
        };

        return new JsonObject
        {
            ["openapi"] = "3.1.0",
            ["info"] = new JsonObject
            {
                ["title"] = "Cuebot local API",
                ["version"] = version,
                [KeyDescription] = "Manage Cuebot's actions, commands, timers and variables. Every request needs 'Authorization: Bearer <token>' "
                                  + "(Servers page). Action, command and timer JSON has the same shape as actions.json / commands.json. "
                                  + "Parameter values are strings and may use %arguments%, ~globals~ and $functions()$.",
            },
            ["servers"] = new JsonArray(new JsonObject { ["url"] = serverUrl }),
            ["security"] = new JsonArray(new JsonObject { ["bearer"] = new JsonArray() }),
            ["paths"] = paths,
            ["components"] = new JsonObject
            {
                ["securitySchemes"] = new JsonObject { ["bearer"] = new JsonObject { ["type"] = "http", ["scheme"] = "bearer" } },
                ["schemas"] = Schemas(),
            },
        };
    }

    private static JsonObject Schemas() => new()
    {
        [SchemaError] = Obj(("error", Str()), ("details", Arr(Ref("Problem")))),
        ["Giveaway"] = Obj(("id", Str()), ("title", Str()), ("status", Str("open, closed, drawn or canceled")), (KeyCommand, Str()),
            ("ticketCost", Int()), ("maxTickets", Int()), ("currency", Str()), ("subscribersOnly", Bool()), ("endsAt", Str()), ("entrants", Int()),
            ("tickets", Int()), ("recent", Arr(Str())), ("winners", Arr(Obj(("name", Str()), ("platform", Str()))))),
        ["Profile"] = Obj(("id", Str("Folder name, like night-owl")), ("name", Str()), ("color", Str("Like #8B5CF6")), ("open", Bool("The open profile"))),
        ["Poll"] = Obj(("source", Str("twitch, youtube or cuebot")), ("kind", Str("poll or prediction")), ("id", Str()), ("title", Str()),
            ("status", Str("active, locked, ended or canceled")),
            (KeyChoices, Arr(Obj(("id", Str()), ("title", Str()), ("votes", Int()), ("points", Int()), ("percent", new JsonObject { ["type"] = "number" })))),
            ("winner", Int()), ("endsAt", Str()), ("totalVotes", Int()), ("totalPoints", Int()), ("currency", Str()), (KeyCommand, Str())),
        ["Problem"] = Obj(("path", Str()), ("message", Str())),
        ["Deleted"] = Obj(("deleted", Bool()), ("id", Str()), ("name", Str())),
        ["Status"] = Obj(("app", Obj(("name", Str()), ("version", Str()), ("runtime", Str()), ("os", Str()), ("instanceId", Str()), ("apiVersion", Str()))),
            ("connections", Arr(Obj(("name", Str()), (KeyState, Str()), ("status", Str())))),
            ("servers", Arr(Obj(("kind", Str()), ("name", Str()), (Enabled, Bool()), ("running", Bool()), ("port", Int()), ("status", Str())))),
            ("counts", new JsonObject { ["type"] = TypeObject, [KeyAdditionalProperties] = Int() }),
            ("chat", Obj(("platforms", Arr(Str())), ("sendablePlatforms", Arr(Str()))))),
        ["ActionSummary"] = Obj(("id", Str()), ("name", Str()), ("group", Str()), (Enabled, Bool()), (KeyQueue, Str()),
            ("triggers", Arr(Obj(("type", Str()), (Enabled, Bool())))), ("subActionCount", Int())),
        ["Action"] = Obj(
            ("id", Str("uuid; generated when missing")), ("name", Str()), ("group", Str()), (Enabled, Bool()),
            (KeyQueue, Str("Action queue name; empty = Default")), ("concurrent", Bool()), ("randomAction", Bool()),
            ("concurrentSubActions", Bool()), ("alwaysRun", Bool()), ("excludeFromHistory", Bool()), ("continueAfterFailure", Bool()),
            ("review", Obj(("approved", Bool()), ("approvedSteps", Arr(Str())))),
            ("triggers", Arr(Ref("Trigger"))), ("subActions", Arr(Ref("SubAction"))), ("layout", Ref("NodeLayout"))),
        ["Trigger"] = Obj(("id", Str()), ("type", Str("A trigger type id from GET /triggers")), (Enabled, Bool()),
            ("settings", new JsonObject { ["type"] = TypeObject, [KeyAdditionalProperties] = Str() }),
            ("alwaysRun", Bool("Run even when a narrower trigger of the same type also matches (ranges such as cheer amounts)")),
            ("layout", Ref("NodeLayout"))),
        ["NodeLayout"] = Obj(("x", Num()), ("y", Num())),
        ["SubAction"] = Obj(("id", Str()), ("type", Str("A sub-action type id from GET /subactions")), (Enabled, Bool()),
            ("parameters", new JsonObject { ["type"] = TypeObject, [KeyAdditionalProperties] = Str() }),
            ("branches", new JsonObject
            {
                ["type"] = TypeObject,
                [KeyDescription] = "Child steps per branch name (e.g. True/False for If, Steps for Group)",
                [KeyAdditionalProperties] = Arr(Ref("SubAction")),
            }),
            ("weight", Num()), ("layout", Ref("NodeLayout"))),
        ["Parameter"] = Obj(("key", Str()), ("label", Str()), ("kind", Enum("text", "multiline", "number", "boolean", "choice", "code")),
            ("default", Str()), (KeyChoices, Arr(Str())), ("language", Str()), ("help", Str()), ("suggestions", Arr(Str()))),
        ["TriggerType"] = Obj(("typeId", Str()), ("name", Str()), ("category", Str()), ("eventTypes", Arr(Str())), ("parameters", Arr(Ref("Parameter"))),
            ("settingsSchema", new JsonObject { ["type"] = TypeObject })),
        ["SubActionType"] = Obj(("typeId", Str()), ("name", Str()), ("category", Str()), ("branches", Arr(Str())), ("dynamicBranches", Bool()),
            ("container", Bool()), ("parameters", Arr(Ref("Parameter"))), ("parametersSchema", new JsonObject { ["type"] = TypeObject })),
        ["Command"] = Obj(("id", Str()), ("name", Str()), ("group", Str()), (Enabled, Bool()), ("mode", Enum("Basic", "Regex")),
            ("location", Enum("Start", "Exact", "Anywhere")), ("commands", Arr(Str("e.g. !hello"))), ("sources", Arr(Str())), ("caseSensitive", Bool()),
            ("globalCooldownSeconds", Num()), ("userCooldownSeconds", Num()), ("minimumRole", Enum("Everyone", "Subscriber", "Vip", "Moderator", "Broadcaster")),
            (KeyDescription, Str("What the command does")), ("reply", Str("Text sent to chat when it runs; one option per line")),
            ("replyMode", Enum("First", "Random", "Rotate")), ("replyAs", Enum("Default", "Bot", "Broadcaster")),
            ("replyTo", Enum("SamePlatform", "AllPlatforms")), ("arguments", new JsonObject { ["type"] = TypeObject, [KeyAdditionalProperties] = new JsonObject { ["type"] = TypeString } }),
            ("include", Bool("Listed by the \"Get commands\" sub-action")), ("ignoreBotAccount", Bool("Ignore the bot account's own messages")),
            ("ignoreInternal", Bool("Ignore messages sent from Cuebot's own chat window")),
            ("allowedUsers", Arr(Str("User name or id that may always run it"))), ("allowedGroups", Arr(Str("Viewer group whose members may always run it"))),
            ("deniedUsers", Arr(Str("User name or id that may never run it"))), ("deniedGroups", Arr(Str("Viewer group whose members may never run it"))),
            ("persistCounter", Bool("Keep the use counter after a restart")), ("persistUserCounter", Bool("Keep each viewer's use counter after a restart")),
            ("linkedActions", Arr(Obj(("id", Str()), ("name", Str()))))),
        ["Timer"] = Obj(("id", Str()), ("name", Str()), (Enabled, Bool()), ("intervalSeconds", Int()), ("repeat", Bool()),
            ("randomInterval", Bool()), ("minIntervalSeconds", Int()), ("maxIntervalSeconds", Int()), ("minChatLines", Int()),
            ("cron", Str("5-field cron, local time")),
            (KeyState, Obj((Enabled, Bool()), ("intervalSeconds", Int()), ("nextFire", Str()), ("chatLines", Int())))),
        ["GlobalVariable"] = Obj(("name", Str()), (KeyValue, new JsonObject()), ("type", Str()), ("persisted", Bool()), ("lastWrite", Str())),
        ["Run"] = Obj(("runId", Str()), ("actionId", Str()), ("actionName", Str()), (KeyQueue, Str()), ("source", Str()),
            (KeyState, Enum("Pending", "Running", "Completed", "Cancelled", "Failed")), ("queuedAt", Str()), ("startedAt", Str()),
            ("completedAt", Str()), ("durationMs", Int()), ("error", Str()), ("depth", Int()),
            ("args", new JsonObject { ["type"] = TypeObject }), ("argsAfterRun", new JsonObject { ["type"] = TypeObject })),
        ["RunResult"] = Obj(("queued", Bool()), ("completed", Bool()), ("success", Bool()), (KeyAction, Obj(("id", Str()), ("name", Str()))),
            ("run", Ref("Run")), ("message", Str())),
        ["ImportPlan"] = Obj(("source", Enum("Cuebot", "StreamerBot")), ("header", new JsonObject { ["type"] = TypeObject }),
            ("items", Arr(Obj(("kind", Str()), ("sourceId", Str()), ("name", Str()), ("group", Str()), ("conflict", Enum("None", "SameId", "SameName")),
                ("conflictTargetName", Str()), ("include", Bool()), ("mode", Str()), ("containsCode", Bool()), ("startsOff", Bool()), ("needsReview", Bool()), ("reviewReason", Str()), ("placeholderCount", Int()),
                ("details", Arr(Str())), ("warnings", Arr(Str()))))),
            ("warnings", Arr(Str())), ("mapped", Arr(Str())), ("placeholders", Int()), ("containsCode", Bool()), ("dependencies", Arr(Ref("ImportDependency")))),
        ["ImportDependency"] = Obj(("kind", Str()), (KeyValue, Str()), ("connection", Str()), ("canvas", Str()), (KeyState, Enum("Present", "Missing", "Unknown")),
            ("note", Str()), ("canMap", Bool()), (KeyChoices, Arr(Str())), ("mappedTo", Str()), ("usedBy", Arr(Str()))),
    };

    // ---- builders --------------------------------------------------------------------------------------------------

    private static JsonObject Op(string id, string tag, string summary, JsonObject[]? parameters = null, JsonObject? body = null, JsonObject? responses = null)
    {
        var op = new JsonObject { ["operationId"] = id, ["tags"] = new JsonArray(tag), ["summary"] = summary };
        if (parameters is { Length: > 0 }) op["parameters"] = new JsonArray([.. parameters]);
        if (body is not null)
        {
            op["requestBody"] = new JsonObject
            {
                ["required"] = true,
                ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = body } },
            };
        }
        var r = responses ?? Ok(new JsonObject { ["type"] = TypeObject });
        r["401"] = ErrorResponse("Missing or wrong token");
        r["403"] = ErrorResponse("Origin not allowed");
        if (id is not ("getStatus" or "getOpenApi")) r["503"] ??= ErrorResponse("That part of Cuebot is not available (its module is not loaded or not ready)");
        op["responses"] = r;
        return op;
    }

    private static JsonObject Ok(JsonObject schema) => Responses(("200", "OK", schema));

    private static JsonObject Responses(params (string Code, string Description, JsonObject? Schema)[] items)
    {
        var r = new JsonObject();
        foreach (var (code, description, schema) in items)
        {
            var response = new JsonObject { [KeyDescription] = description };
            if (schema is not null) response["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schema } };
            r[code] = response;
        }
        return r;
    }

    private static (string, string, JsonObject?) Bad() => ("400", "Invalid request (details lists each problem)", Ref(SchemaError));
    private static (string, string, JsonObject?) NotFound() => ("404", "Not found", Ref(SchemaError));
    private static (string, string, JsonObject?) Err(string code, string description) => (code, description, Ref(SchemaError));

    private static JsonObject ErrorResponse(string description) => new()
    {
        [KeyDescription] = description,
        ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = Ref(SchemaError) } },
    };

    private static JsonObject ChatMessage() =>
        Obj(("platform", Str()), ("id", Str()), ("user", Str()), ("userId", Str()), ("text", Str()), ("time", Str()), ("roles", Str()),
            ("color", Str()), ("amount", Str()), ("channelId", Str()), ("canDelete", Bool()), ("deleted", Bool()));

    private static JsonObject SpeechState() =>
        Obj((Enabled, Bool()), ("paused", Bool()), ("queueLength", Int()), ("current", Str("The text playing, or null")), ("stepped", Bool()));

    private static JsonObject Saved(string key, string schema) => Obj((key, Ref(schema)), ("warnings", Arr(Ref("Problem"))));

    private static JsonObject IdParam(string description) => PathParam("id", description);

    private static JsonObject PathParam(string name, string description) => new()
    {
        ["name"] = name, ["in"] = "path", ["required"] = true, [KeyDescription] = description, ["schema"] = Str(),
    };

    private static JsonObject Query(string name, string description, JsonObject? schema = null, bool required = false) => new()
    {
        ["name"] = name, ["in"] = "query", ["required"] = required, [KeyDescription] = description, ["schema"] = schema ?? Str(),
    };

    private static JsonObject Ref(string name) => new() { ["$ref"] = $"#/components/schemas/{name}" };
    private static JsonObject Str(string? description = null) => description is null ? new() { ["type"] = TypeString } : new() { ["type"] = TypeString, [KeyDescription] = description };
    private static JsonObject Int() => new() { ["type"] = "integer" };
    private static JsonObject Num() => new() { ["type"] = "number" };
    private static JsonObject Bool(string? description = null) => description is null ? new() { ["type"] = "boolean" } : new() { ["type"] = "boolean", [KeyDescription] = description };
    private static JsonObject Arr(JsonObject items) => new() { ["type"] = "array", ["items"] = items };
    private static JsonObject Enum(params string[] values) => new() { ["type"] = TypeString, ["enum"] = CatalogJson.Strings(values) };

    private static JsonObject Obj(params (string Name, JsonObject Schema)[] properties)
    {
        var props = new JsonObject();
        foreach (var (name, schema) in properties) props[name] = schema;
        return new JsonObject { ["type"] = TypeObject, ["properties"] = props };
    }
}
