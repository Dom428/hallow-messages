# Hallow Messages - roadmap

## 1.2 (this version)
- Call from PC (`src/Calls12.cs`): Call in a conversation's header / right-click menu (one person, never a group) and on New
  message's contacts; a dial pad window (Ctrl+D) with keys, Delete, Paste (the first number in the clipboard's text - only when
  clicked), SIM choice when the phone reports two or more; `msg-dial <number> <sim|-> <requestId>` / `msg-end-call` (Hallow Remote 1.32)
- "Calling ... on your phone" (the dial pad + a bar in the window) with End call; stages asking / waiting / calling / ending /
  ended / failed from the `dial` / `end-call` events and the phone's `call` offhook / idle; 45 s without the phone = "not connected"
- Plain reasons: Remote too old (unknown command / version < 1.32), phone app too old (no `dial` cap), not allowed (`dialOn` off or
  no Phone permission), phone not connected, refused (busy, ...); nothing is queued when a pre-check fails
- DialRules (the same as Remote 1.32 and Remote for Android 1.9): emergency numbers and service codes never leave the PC
- Settings > Calls from your PC (works now / why not); status.json `callingFromPc` (a boolean - never the number)

## 1.1
- Pop-ups for new texts (`src/Controller11.cs`, `src/Toasts.cs`): own corner cards (never a MessageBox / Windows toast), sender,
  text, picture thumbnail, reply box + Send, Mark as read, Open; one per conversation, newest on top, three at most; auto-close after
  12 s idle (paused while pointed at / typing / sending); only while running (window or tray)
- No pop-ups during a full-screen game (game list + SHQueryUserNotificationState busy / D3D full screen / presentation) or Do Not
  Disturb / Focus Assist (WNF quiet-hours profile, QUNS quiet time, "Get notifications" off) - counted, one line afterwards
- Settings: pop-ups on / off, "Hide message text in pop-ups"
- Groups (`src/Groups11.cs`): title from the people or the group's name, member line, sender label per incoming text (fromName >
  members > one-to-one conversation's name > number), replies to everyone through `msg-send` with a comma list (Remote 1.31.1
  `send-group` job -> Remote for Android 1.8.1 sends one MMS group text); with an older Remote / phone app the box says why

## 1.0
- Talks only to Hallow Remote 1.31's family pipe (`msg-*`); states for Remote not installed / not running / too old, not paired,
  Messages off, SMS permission missing, some permissions missing, phone away, Remote gone mid-session
- Conversation list: names, photos, snippet, time, unread, local pins, search (list at once + `msg-search` across every text)
- Conversation: bubbles, day lines, group senders, sent / delivered / sending / failed + Retry, MMS pictures inline (click opens),
  links opened only on click (http / https only), copy, older pages
- Compose: Enter sends, Shift+Enter newline, GSM-7 / UCS-2 character and segment counter, drafts per conversation, 2-minute
  timeout to "failed"; New message to a number or a contact
- Phone notifications: live (`msg-watch`), inline reply (`msg-reply`), Dismiss, Clear all (asks)
- Incoming call notice with Decline (`msg-decline-call`)
- Own corner notices for texts and calls, quiet during games (one summary afterwards), read marks kept on this PC
- Settings: notices, preview, start with Windows in the tray (off by default), close to tray, look, Forget everything (`msg-forget`)
- Family pipe, status.json (counts only), theme.json light / dark + accent, crash reports, own updates (Dom428/hallow-messages),
  --snap, tests against a fake Remote pipe

## Not verified yet
- 1.2 with a real phone: a call actually placed by Remote for Android 1.9 (TelecomManager.placeCall, the default phone app), the
  SIM picked on a dual-SIM phone, End call ending it, the offhook / idle events closing "Calling ...", and Android's own emergency
  list refusing a local number the PC's list doesn't know. Tested only against the fake Remote (and Remote 1.32 + the phone side
  were tested by Remote for Android's cross tests)
- 1.2's dial pad window by hand (focus, Enter, Esc, Ctrl+V) - the snaps draw its card
- 1.1 on a real PC: Do Not Disturb / Focus Assist detection on Windows 11 24H2 (the WNF state is undocumented), typing in a pop-up
  that wasn't activated (it takes focus when clicked), pop-ups staying out of a real full-screen game
- 1.1 with a real phone: group member names and per-text senders from a real MMS group, and a group reply arriving as ONE group
  text for everyone (Remote for Android 1.8.1 builds the MMS itself - carrier MMS settings, mobile data)
- Against the real Hallow Remote 1.31 (built in parallel): the exact JSON of each `msg-*` answer and event. Hallow Messages reads
  the names the contract gives plus common alternatives; the shapes it expects are in `src/Model.cs` / `src/Remote.cs`.
  Open questions for Remote: does `msg-status` carry the current notifications (assumed: `notifications:[...]`), the send result
  event's name (`sent` / `send-result` with `jobId`), and whether `msg-watch` takes a cursor (sent back only when Remote gives one)
- A real phone end to end (Remote for Android 1.8): sending, delivery reports, MMS fetch, RemoteInput replies, call decline
- The corner notices and the tray by hand on a real desktop; game detection while texts arrive

## Next
- Sending a picture (MMS) when Remote for Android can do it without being the default SMS app
- Hallow Hub card and Hallow Setup / Updates listing
- Marking a text read on the phone too, if Android ever allows it for non-default apps
- Contact photos cached in memory across windows; a contacts picker for New message (when Remote offers `msg-contacts`)
