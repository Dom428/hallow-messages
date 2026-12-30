# Hallow Messages - roadmap

## 1.9 (this version)
- A new look (the family's Graphite): neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left with
  Settings at the bottom (`Rail.cs`), the open conversation as a round card, call and message bars as round cards. The bubble colours are
  unchanged; the grey choice is a neutral grey now. No feature changed

## 1.8
- Switches, tabs and option buttons work for screen readers and other accessibility tools (`Switches.cs`)

## 1.7
- Contact photos kept in memory across windows (`src/Photos17.cs`): `LruCache<T>` (least recently used, capped by count and by size,
  whichever first; an entry bigger than the cap is never kept) and `PhotoBook<T>` (decoded photos keyed by content - SHA-256 + length of
  the phone's bytes - with owners `t:<thread>` / `c:<contact>`: a different photo (or none) for an owner lets the old one go at once
  unless another owner still shows it; bytes that don't decode aren't tried again). One shared book, `Photos.Book`: 200 photos or
  30 MB, decoded once at 128 px and frozen, used by the list, the conversation header, New message, the pop-ups and the Calling card.
  Memory only (there was never a photo cache on disk); Forget everything and `threads-removed` clear it
- Smoother fast back-and-forth texting: a redraw (every text that arrives or goes) no longer decodes any photo again, nor the pictures
  in the open conversation (`Photos.PictureFile` / `PictureBytes`: MMS files by path + write time, pictures sent from this PC by
  content, 60 or 48 MB). The round picture is always its fixed size - photo or initials - so nothing moves when one arrives
- No API or status.json change; `--snap` adds photos in the list / conversation, a changed and a removed photo, and a pop-up

## 1.6
- Who is on iPhone or Android (`src/Folder16.cs`): Hallow Remote 1.38 passes Remote for Android 1.17's optional thread field `device`
  (`iphone` / `android`, from Hallow Messages for Android 1.12: set by you or strong evidence) on; `Conversation.Device`, kept in the full
  history's thread records; the newest thread object wins (one without it clears it). A small muted tag in a one-to-one header only;
  absent or anything else = nothing shown, never a guess
- The other person's bubbles in their own colour: Default = a soft tint by phone type (blue iPhone, lilac Android, slate not known), moved
  to sand / rose when the accent in use is within 40 degrees of its hue; Grey = the old look (`Bubbles` in settings.json: `default` /
  `grey`; older files load as default). Every tint 4.5:1 or more with the bubble text in both looks (checked in the tests)
- `threads-removed` (msg-watch, Hallow Remote 1.38: conversations the phone no longer lists - Spam & blocked, or deleted there):
  dropped from the list, the full history (`HistoryStore.DropThreads`, the log rewritten without them), pins, read marks, drafts,
  unsent texts, search results, pop-ups and the open view; a text from one of them in the same batch never pops up. Hallow Remote 1.37
  never sends it: nothing is dropped
- status.json unchanged; `--snap` adds the iPhone / Android / not known conversations, Grey bubbles, Settings and a removed conversation

## 1.5
- Send a picture from the PC (`src/Picture15.cs`): Attach (the picture button: `IShell.PickImage`, Windows' Open dialog), a picture
  file dropped on the compose area, or Ctrl+V / the box's own Paste menu (`IShell.PasteImage`: a clipboard image as PNG, or a copied
  picture file - read only then, never otherwise; fenced in test mode). `Pictures.Prepare`: WIC decode, EXIF orientation 3 / 6 / 8,
  scaled to 1600 px on the longest side, flattened on white (Bgr24), JPEG 85 -> 75 -> 65, then x0.8 steps (down to 320 px) until
  <= 300 KB (and never over `pictureMax`, 1 MB). A chip with the thumbnail, size and Remove; the bubble shows the picture from memory
  (`MmsPart.Bytes`, never on disk). `msg-send-picture <to[,to]> <base64 JPEG> <base64 text|-> <clientId>` (Hallow Remote 1.36, cap
  `pictureV` + `picture`); results through the existing `sent` event, Retry resends the picture, 5 minutes before "didn't confirm"; the
  phone's own sent MMS is matched to the pending picture (picture to picture, text to text). Older Remote / phone app, no SMS
  permission, a group without group sending: the picture button says why, nothing is sent
- Contacts in New message (`src/Contacts15.cs`): `msg-contacts [refresh|-] [offset] [count]` in pages of 500 (12 at most) when New
  message opens and on Refresh; `pending` until the phone's `contacts` event; search by name (names starting with it first) or
  digits; favourites first; a contact with several numbers asks which (kind or label); several people = chips and one group text
  (needs `groupSend`; 20 at most; an existing group with the same people is reused); Enter adds a typed number or the one match,
  Backspace removes the last. Without `contactsV` / `contactsList` / `contactsOn`: why, and typing a number as before. Memory only;
  Forget everything clears it
- status.json unchanged (no names, numbers or pictures); `--snap` adds the picture and contacts screens

## 1.4
- Answer calls on your PC (`src/Answer14.cs`, `src/HandsFree14.cs`): Answer on the incoming-call bar and notice only when Hallow
  Remote is 1.35+ (`answerV`) and the phone says `answer` + `answerOn`; `msg-answer-call <requestId> <pc|phone>`,
  `msg-call-audio <pc|phone> <requestId>`, `msg-end-call`; msg-watch `answer-call` / `call-audio` events and the call's `audio`
- This PC's side of the Bluetooth Hands-Free Profile, Windows APIs only: the phone's hands-free endpoints found through Core Audio
  (MMDevice; KS filter id with BTHHFENUM, or "Hands-Free" in the name; the one named like Remote's `phone.name`, the only one, or
  the one picked in Settings), connected with `KSPROPSETID_BtAudio` / `KSPROPERTY_ONESHOT_RECONNECT` through IKsControl on the
  endpoint's KS filter (what Sound settings' Connect does) and disconnected afterwards with `ONESHOT_DISCONNECT` when this app
  connected it; made the default *communications* render + capture device for the call (IPolicyConfig) and put back after;
  Mute = IAudioEndpointVolume on the default microphone, undone at the end. Windows.ApplicationModel.Calls.PhoneLineTransportDevice
  is not used (restricted capability; DeniedBySystem for apps other than Phone Link on Windows 11)
- Answer connects first (up to 8 s), then asks the phone with `pc`; if this PC has no usable link it answers with `phone` and shows
  the guide. 30 s without an answer from the phone = not connected (put back). Stop while answering never sends End call
- Settings > Calls on this PC: six steps (Remote 1.35, phone app 1.12, its switch, its permission, paired, hands-free audio) with
  Open Bluetooth settings / Open Sound settings (ms-settings: pages), Connect now, Check again, and a device choice
  (`HandsFreeDevice` in settings.json - 1.3's settings load unchanged)
- status.json adds `callOnPc` / `callSoundOnPc` (no names, numbers or devices)

## 1.3
- Full history on this PC (`src/History13.cs`): off by default; `msg-history <cursor|-> <limit> <sinceMs> <waitS>` (Hallow Remote 1.33
  -> Remote for Android 1.10's `fetch-history` job), pages of 200 newest first, 2 s apart at least, back-off 10 s .. 10 min after an
  error, `pending` = ask the same page again; state.json keeps the cursor (resumable); after the first pass it catches up from the
  newest until a page holds nothing new; texts from `msg-watch` are kept as they arrive
- The store: `%APPDATA%\HallowMessages\history\log.bin` - append-only records [len][12-byte nonce][AES-256-GCM ciphertext + 16-byte
  tag] (BCrypt, AAD "HMH1"), the 32-byte key in key.bin sealed with DPAPI (CurrentUser + entropy); a torn tail is cut off, a damaged
  record stops the load there (Settings says so), a key from another account starts again; compaction when the file is 3x what's live
- Search over the history (word index with prefixes, "phrases", from:, from:me, has:picture, before:/after:/on: with
  today/yesterday), jump to a text (40 either side, marked, Show the newest), Load older from the history first
- Settings: on/off, how far back (3 months / 1 year / everything), Pause, counts + size, Forget history (asks, Danger); Forget
  everything forgets the history too
- Scheduled texts (`src/Schedule13.cs`): `msg-schedule <to> <atMs> <base64> <clientId|-> [scheduleId]`, `msg-schedule-cancel <id>`,
  `msg-schedules [refresh]`, `schedule` / `schedule-cancel` / `schedules` events; Schedule window (day + time + quick picks);
  Scheduled tab (Edit, Cancel it - asks; late > 1 day: Send now - asks); inexact alarms said; nothing sent to an older Remote / phone
- Phone backups: `msg-backups` (names, sizes, dates, folder, keep) in Settings; a `backup` event refreshes it
- status.json: `scheduled`, `historyOn`, `historyTexts` (counts only); the family pipe can open `scheduled`

## 1.2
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
- 1.7 on a real PC with a real phone: how smooth fast back-and-forth texting feels now (the photo and picture decoding is gone from
  every redraw, but the window is still rebuilt per change), memory use with a few thousand contacts with photos in New message (capped
  at 200 photos / 30 MB, so older ones are decoded again when scrolled back). Tested with drawn photos and the fake Remote only
- 1.6 with a real phone: Remote for Android 1.17 with Hallow Messages for Android 1.12 sending `device` and Hallow Remote 1.38
  sending `threads-removed` when a conversation goes to Spam & blocked. Tested against the fake Remote only
- 1.5 with a real phone: a picture from this PC really going out as an MMS from Remote for Android 1.14 (one person and a group,
  carriers' size limits for a ~300 KB JPEG, the sent MMS coming back as the same bubble), and a real contacts list of a few
  thousand with photos (time to arrive, the search). Also by hand: dragging a file from Explorer, Ctrl+V of a screenshot and of a
  copied file, the Open dialog. Tested against the fake Remote, and Remote 1.36 + the phone side by Remote for Android's cross tests
- 1.4 with a real phone and Bluetooth: that ONESHOT_RECONNECT brings up a phone's HFP link from a normal app, that the phone then
  routes the answered call's audio to this PC (Android 12+ setCommunicationDevice to the PC's SCO device), and that the voice
  really plays through the hands-free endpoints without Phone Link running (Windows may need an app pumping audio between the
  hands-free endpoints and this PC's own speakers/mic - not built; if it's needed, the call's sound stays silent on the PC and
  Move audio to phone is the way back). Tested only against FakeAudio and the made-up Remote (and Remote 1.35 + the phone side by
  Remote for Android's cross tests). WinAudio's COM declarations were checked against the Windows SDK headers but never run here
- 1.3 with a real phone: a full history pass over tens of thousands of texts (time, Remote for Android 1.10's paging cursor at equal
  dates, memory), a scheduled text actually sent by the phone's alarm with the PC off (exact and inexact alarms, after a reboot),
  the late (> 1 day) hold, and a real backup arriving from Hallow Messages for Android 1.3. Tested against the fake Remote, and
  Remote 1.33 + the phone side by Remote for Android's cross tests
- 1.3's Schedule window by hand (Enter, Esc, typing a time in another culture's format)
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
- ~~Hallow Hub card and Hallow Setup / Updates listing~~ - done (Hub 2.42 card, Setup lists it)
- Marking a text read on the phone too, if Android ever allows it for non-default apps
- ~~Contact photos cached in memory across windows~~ - done in 1.7 (`src/Photos17.cs`)
