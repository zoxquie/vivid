namespace Vivid
{
    /// <summary>
    /// Every setting the search knows: page | tab | group | name | other words people use for it. A name must be spelled
    /// like on its page, so the search can scroll to it; when it isn't there right now, the page still opens.
    /// "What the list shows>name on the page" is for names that say little on their own.
    /// </summary>
    static class SearchIndex
    {
        public const string Rows = @"
Aim|0|Trainer|Aim trainer exercise>Exercise|trainer practice warm up flick tracking
Aim|0|Trainer|Field of view|fov
Aim|0|Trainer|Aim trainer hit sounds>Hit sounds|
Aim|0|Trainer|Aim trainer length>Seconds|
Aim|0|Trainer|Aim trainer target size>Targets|
Clean|0|Came with the PC|Uninstall the ticked ones|debloat bloatware remove apps
Clean|0|Windows|Old updates and Windows versions|disk space windows.old
Clean|0|Your files|Move the ticked ones|big files recycle bin space
Clips|0|Keys|Clips folder>Folder|
Clips|0|Keys|Open the folder|
Clips|0|Keys|Save a clip|record highlight replay shadowplay instant
Clips|0|More than clips|Make a montage|edit video join clips music tiktok shorts vertical highlight reel compilation
Clips|0|More than clips|Record until I stop|recording video obs
Clips|0|More than clips|Red dot while recording|
Clips|0|More than clips|Save only 15 seconds|
Clips|0|More than clips|Save only the last minute|
Clips|0|More than clips|Take a picture|screenshot photo capture
Clips|0|Privacy|Hide my overlays|stream obs discord hidden
Clips|0|Separate tracks|Game sound on its own track>Game|track audio separate
Clips|0|Separate tracks|Microphone on its own track>Microphone|track audio separate mic
Clips|0|Separate tracks|Other apps on their own track>Other apps|track audio separate spotify
Clips|0|Separate tracks|Voice chat on its own track>Voice chat|discord track audio separate
Clips|0|Sound|Clip volume>How loud|
Clips|0|Sound|Microphone noise gate>Quiet when you don't talk|noise gate keyboard mic
Clips|0|Sound|Tell me it's saved|
Clips|0|Sound|Sound in clips>What the PC plays|
Clips|0|Sound|Microphone in clips>Your microphone|mic voice
Clips|0|Video|Clip frames a second>Frames a second|fps 240 120 60
Clips|0|Video|Clip length>Length|seconds minutes
Clips|0|Video|Clip quality>Quality|bitrate size file
Clips|0|Video|Clip resolution>Size|resolution 1080p 1440p 720p
Crosshair|0|When and where|Only while you play|
Discord|0|On your profile|FPS in my Discord status>FPS|rich presence playing profile
Discord|0|On your profile|Filter in my Discord status>The filter you use|rich presence
Discord|0|On your profile|Time in my Discord status>How long you've been playing|rich presence elapsed
Discord|0|Privacy|Games that stay hidden>None|private hide discord status
Downloads|0|Afterwards|Turn the PC off after downloads>When everything is finished|shutdown shut down sleep overnight steam
Downloads|0|While you play|Hold downloads during a game|pause steam epic launcher bandwidth lag
Downloads|0|While you play|Tell me when one waits|download message
Drives|0|Options|Tell me when one gets worse|drive ssd failing warning
Programs|0|Fresh PC|Install what's ticked|new pc setup discord steam obs winget
Sound|0|Balance|Game and chat|chatmix chat mix discord volume balance dial friends louder
Sound|0|Balance|On the chat side|discord teamspeak balance
Translate|0|Languages|Translation stays on screen>Answer stays|translator seconds
Translate|0|Languages|Translate into|language translator
Translate|0|Languages|Written in|language translator from
Translate|0|Reading|Another alphabet|russian chinese japanese korean ocr language
Translate|0|Start|Translator key>Key|translate hotkey
Translate|0|Start|Same spot again|translate chat box key
Extras|0|Look|Notes and timers background>How solid|
Extras|0|Look|Music size>Music|
Extras|0|Look|Notes size>Notes|
Extras|0|Look|Move notes and timers>Position|
Extras|0|Look|Timers size>Timers|
Extras|0|Music|Next song|
Extras|0|Music|Only when it changes|
Extras|0|Music|Play or pause|
Extras|0|Music|Previous song|
Extras|0|Music|Show the song over the game|spotify youtube now playing
Extras|0|Notes|Another line|
Extras|0|Notes|Leave out what's done|
Extras|0|Notes|Notes over the game>Show it over the game|notes todo checklist
Extras|0|Notes|Notes key>Show or hide|
Extras|0|Notes|Start over|
Extras|0|Notes|Tick off the next line|
Extras|0|Timers|New timer|countdown crate
Extras|0|Timers|Timer sound>Sound at the end|
Filters|0|Color|Hue rotation|color
Filters|0|Color|Saturation|vibrance color vivid digital
Filters|0|Color|Temperature|warm cold blue light
Filters|0|Color|Tint|
Filters|0|Light and tone|Brightness|gamma light dark
Filters|0|Light and tone|Contrast|
Filters|0|Light and tone|Highlights|bright snow glare
Filters|0|Light and tone|Shadows|dark black equalizer
Filters|0|Night|Night vision|dark shadows see gamma
Focus|0|Breaks|Break reminder>Remind me every|break pause rest reminder
Gear|0|Test|Mouse test>Mouse|polling rate hz double click wheel dpi
Gear|0|Test|Keyboard test>Keyboard|ghosting rollover stuck keys chatter
Gear|0|Test|Monitor test>Screen|dead pixel ghosting bleed gradient black level
Gear|0|Test|Controller test>Controller|drift stick
Pin|0|Options|Let go when the game closes|pinned windows
Pin|0|Keys|Pin the window in front|always on top overlay key
Pin|0|Keys|Clicks through pinned windows>Clicks through on / off|click through
Stream|0|Streamer mode|Streamer mode on by itself>On by itself|obs streamlabs automatic
Stream|0|Hidden from viewers|Hide this window from viewers>This window|stream privacy
Stream|0|Hidden from viewers|No notifications while streaming>No notifications|
Focus|0|Other screens|Dim the other screens>How dark|dim other monitors second screen
Focus|0|While you play|Notifications|do not disturb quiet windows
Focus|0|While you play|Sticky Keys questions|shift five times
Focus|0|While you play|Windows key|block disable start menu
Games|0||Microphone for one game>Microphone|
Games|0||No mouse acceleration|enhance pointer precision raw
Games|0||Pointer speed|mouse sensitivity windows
Games|0||Headset for one game>Sound comes from|headset speaker output device
Games|0||Crosshair for one game>Crosshair|
Games|0||Filter for one game>Filter|
Games|0||Resolution for one game>Resolution|stretched per game 4:3
Games|0||Try the resolution|
Games|0||Share this setup|code discord
Games|0||Bass boost for one game>Bass boost|
Games|0||Full power for one game>Full power|power plan performance
Games|0||HDR for one game>HDR|high dynamic range
Games|0||Overlay layout|
Games|0||Competitive or story setup>Start with|competitive story preset
Games|0||Stats overlay for one game>Stats overlay|fps per game
Games|0||Quiet other apps in one game>Turn other apps down|
Games|0||Refresh rate for one game>Refresh rate|
Crash|0|Options|Tell me right away|crash message notify
History|0|Prove it|Test a setting>Sessions|prove a/b ab test compare benchmark does it help fps
News|0|Your games|Only updates|patch notes filter sales events
News|0|Your games|Newest ones on Home|patch notes home
History|0|Options|Delete everything|clear history remove
History|0|Options|Your week|recap weekly card share hours stats
History|0|Options|Note my sessions|record playtime track
History|0|Options|Tell me how it went|recap message after game
Keys|0|Built in|Filters on / off|
Keys|0|Built in|Next filter|
Keys|0|Built in|Only the game loud|
Keys|0|Built in|Quick menu|f10
Keys|0|Built in|Save a clip|
Keys|0|Built in|Show / hide Batware|
Keys|0|Built in|Stats overlay|
Keys|0|Built in|Crosshair on / off|
Keys|0|Built in|Next crosshair|
Keys|0|Built in|Previous crosshair|
Keys|0|Yours|New keybind|hotkey shortcut macro add
Net|0|Good to know|Downloads cause lag spikes|pause windows update
Pad|0|Battery and buzz|Tell me when the battery is low|controller charge
Pad|0|Battery and buzz|Vibration|rumble buzz haptic
Pad|0|Quick menu|Quick menu from the controller>Open it with the controller|gamepad xbox playstation quick menu
Pad|0|Quick menu|Buttons that open the quick menu>Press|combo buttons quick menu controller
Pad|0|Sticks|All the way out|circularity stick edge
Pad|0|Sticks|Drift test|stick drift deadzone dead zone controller joystick
Quick|0|Look|Move the quick menu>Anywhere else|
Quick|0|Look|Quick menu background>How solid|
Quick|0|Look|Quick menu side>Side|
Quick|0|Look|Quick menu size>Size|
Quick|0|Look|What's in the quick menu>What's in it|items quick menu
Quick|0|Open it|Quick menu closes after>Closes after|
Quick|0|Open it|Quick menu key>Key|f10 hotkey overlay menu
Quick|0|Open it|Quick menu|
Rust|0|Raid costs|Raid costs>Break through|raid cost c4 rockets satchel explosive sulfur
Rust|0|Shortcuts|Filter, crosshair and resolution|
Rust|0|Shortcuts|Your sensitivity in other games|
Screen|0|How|Key for the stretched resolution>Key|hotkey stretched toggle
Screen|0|How|Normal while you alt-tab|desktop
Screen|0|How|Refresh rate|hz hertz 144 240
Screen|0|How|Stretch or black bars>When the shape is different|stretched black bars aspect ratio 4:3 scaling
Settings|0|Animations|Animation speed|
Settings|0|Animations|Animations|motion smooth off
Settings|0|Animations|Changing pages|
Settings|0|Animations|Click animation|ripple
Settings|0|Animations|Light under the mouse|
Settings|0|Colors|Base color of the app>Base|background black dark color
Settings|0|Colors|Glow in the app>Glow|
Settings|0|Colors|Lines around panels|
Settings|0|Colors|Logo in the main color|
Settings|0|Colors|Main color|accent theme
Settings|0|Colors|Second color, for fades|
Settings|0|Colors|Small text brightness|
Settings|0|Layout|Groups|sidebar categories tabs
Settings|0|Layout|Open groups|sidebar collapse expand accordion one at a time
Settings|0|Layout|First page when it opens>Open on|
Settings|0|Layout|Page names|sidebar icons compact
Settings|0|Layout|Pages in the side bar|
Settings|0|Layout|Side bar left or right>Side|
Settings|0|Messages|Move messages>Anywhere else|
Settings|0|Messages|Back to the original look|
Settings|0|Messages|On-screen messages|osd popup toast
Settings|0|Messages|Message size>Size|
Settings|0|Messages|How long messages stay>Stays for|
Settings|0|Messages|Message style>Style|
Settings|0|Messages|Where messages show>Where|
Settings|0|Shape|Panel corners>Corners|
Settings|0|Shape|Panel style>Panels|glass flat outline
Settings|0|Shape|Size of everything|scale zoom bigger text dpi
Settings|1|Colors|New background every day>A new one by itself|
Settings|1|Colors|Match the app's theme|background color
Settings|1|Colors|Save this background>Save this one|
Settings|1|Colors|Suggested colors|
Settings|1|Colors|Surprise me|random background
Settings|1|Motion|Background brightness>Brightness|
Settings|1|Motion|Click animation|ripple
Settings|1|Motion|Background detail>Detail|
Settings|1|Motion|Background follows the mouse>Reacts to you|
Settings|1|Motion|Background speed>Speed|
Settings|1|Motion|Stars in the background>Stars|
Settings|1|Panels|Frosted panels>Frost|blur glass
Settings|1|Panels|How see-through panels are>How solid|
Settings|1|Performance|Frames a second|
Settings|1|Performance|Keep moving in the background|
Settings|1|Performance|Use the graphics card|gpu off light
Sound|0|Bass boost|Bass boost for which apps>Bass for|only game app
Sound|0|Bass boost|Bass boost>How much|bass strength gain db louder
Sound|0|Bass boost|Bass boost method>Made by|
Sound|0|Bass boost|Key for bass boost>On / off key|bass hotkey
Sound|0|Bass boost|Only while I play|
Sound|0|Bass boost|Bass boost range>Reaches up to|bass frequency hz
Sound|0|Devices|Microphone|mic input device
Sound|0|Devices|Headset or speakers>Sound comes from|output headset speakers device
Sound|0|Equalizer|Equalizer|eq bands apo treble
Sound|0|Equalizer|Equalizer presets>Ready-made|
Sound|0|Equalizer|Equalizer APO|install eq
Sound|0|Mixes|Save these volumes|mixer mix preset
Sound|0|Mixes|Volume keys|
Sound|0|Quiet|How quiet other apps get>Down to|
Sound|0|Quiet|Key for quiet mode>Key|
Sound|0|Quiet|Turn other apps down|quiet mute discord spotify
Stats|0|Look|Move the stats overlay>Anywhere else|
Stats|0|Look|Stats overlay background>Background|
Stats|0|Look|Stats overlay color>Color|
Stats|0|Look|Stats overlay corner>Corner|position move
Stats|0|Look|FPS graph|
Stats|0|Look|From the side|
Stats|0|Look|From the top or bottom|
Stats|0|Look|Names next to the numbers>Names|
Stats|0|Look|Stats overlay size>Size|
Stats|0|Look|Stats overlay style>Style|
Stats|0|Look|Warning colors|
Stats|0|Numbers|1% low|stutter
Stats|0|Overlay|Allow the FPS counter|permission missing dash zero fps
Stats|0|Numbers|CPU|
Stats|0|Numbers|Clock|
Stats|0|Numbers|Download|
Stats|0|Numbers|FPS|frames counter overlay
Stats|0|Numbers|Frame time|
Stats|0|Numbers|GPU|
Stats|0|Numbers|GPU temperature|heat hot
Stats|0|Numbers|Memory|ram
Stats|0|Numbers|Ping|latency ms
Stats|0|Numbers|Time played|
Stats|0|Overlay|Stats only while you play>Only while you play|
Stats|0|Overlay|Stats overlay key>Show / hide key|
Stats|0|Overlay|Stats overlay|fps counter show hide
Settings|2|System use|How much the app may use>Level|light balanced full cpu usage performance
Settings|2|Display|Filter method>Method|screen matrix gamma ramp exclusive fullscreen
Settings|2|Display|NVIDIA Digital Vibrance|nvidia
Settings|2|Display|Full gamma range|unlock limit
Settings|2|Accessibility|Color blind mode|colorblind deuteranopia protanopia tritanopia
Settings|2|App|Launch with Windows|startup autostart boot
Settings|2|App|Start minimized|tray
Settings|2|App|Keep running in the tray|close quit exit
Settings|2|App|Smooth changes|fade
Settings|2|Maintenance|Restore normal colors|reset fix screen
Settings|2|Maintenance|Preview screenshot|picture before after
Settings|2|Maintenance|Settings folder|files appdata
Settings|2|Maintenance|About|version changelog what's new
Settings|2|Updates|Update automatically|github
Settings|2|Safety|Back up now|backup save settings export file
Settings|2|Safety|Every week by itself|automatic backup copy
Settings|2|Safety|Go back to a backup|restore import undo settings
Settings|2|Help|Check that everything works|self-test diagnose problem broken not working report
Settings|2|Help|Every switch in one list|overview all features on off status
Settings|2|Help|Keys in this window|keyboard shortcuts hotkeys tab back forward f1
Settings|2|Help|Set up Batware|first start welcome tour wizard popup
Auto|0||Switch when it gets dark|night automatic day
Auto|0||Night profile|dark filter
Auto|0||Filters only in game|desktop normal colors";

        /// <summary>The pages themselves, with what people might call them.</summary>
        public const string Pages = @"
Crash|crash crashed why closed error freeze froze blue screen restart bsod event log fix
Discord|rich presence profile playing status show friends activity
Translate|translate translator language ocr text screen chat foreign russian spanish chinese read
Programs|update updates upgrade install apps winget new pc fresh setup software programs
Drives|ssd hdd hard disk nvme smart wear life health failing dying temperature drive
Downloads|download steam epic pause hold bandwidth shutdown turn off sleep when done
Routine|launch open apps together one click macro start evening discord spotify headset
News|patch notes updates news changelog steam what changed season
Home|start overview game ready dashboard
Filters|color filter vibrance brightness saturation nvidia freestyle screen preset profile
Crosshair|reticle dot aim designer custom crosshair sight
Auto|day night automatic dark schedule
Screen|resolution stretched 4:3 black bars refresh rate hz custom nvidia monitor hdr brightness
Library|games cover playtime hours steam epic launch play installed
Games|per game setup profile add game
Aim|sensitivity converter sens dpi cm 360 trainer aimlab kovaak practice
Rust|wipe raid cost sulfur
Clips|record recording highlight replay shadowplay video capture trim
History|sessions fps average playtime lag finder compare recap week
Stats|fps counter overlay cpu gpu temperature ping performance
Quick|f10 overlay menu in game
Extras|notes timers music todo countdown spotify song
Second|second screen monitor dashboard other monitor panel
Gear|gear hardware devices mouse keyboard headset polling rate synapse g hub icue armoury crate steelseries razer logitech corsair optimize peripherals usb
Pin|pinned windows pin always on top overlay map guide youtube video browser picture in picture
Stream|streamer mode stream obs discord share hide privacy twitch
Sound|volume mixer bass boost equalizer eq headset microphone audio
Pad|controller gamepad xbox playstation stick drift battery
Keys|keybind hotkey shortcut keyboard
Boost|optimize optimizer fps performance speed tweak power background startup faster
Clean|cleaner debloat temporary files disk space uninstall junk remove
Net|connection ping wifi internet lag packet loss router
Focus|notifications windows key dim break do not disturb
Settings|look theme background options";
    }
}
