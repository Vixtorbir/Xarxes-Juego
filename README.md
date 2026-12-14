# XJO - Project Deliverable: latency and jitter

Multiplayer arena game made for Xarxes per a Jocs Online. It starts from our Deliverable 4 game: the players meet in a lobby with a chat over TCP, the host presses Start, and everybody moves and shoots over UDP. The host owns the world and replicates it to every client (Labs 6 and 7). In this deliverable every UDP packet is acknowledged and what must arrive arrives (Lab 8), and the game hides the latency with client-side prediction, server reconciliation, entity interpolation and lag compensation (Lab 9).

**Group:** Víctor Cárdenas Hormigo, Marc Amo Mateu, Noa Pont, Pau González

**Unity version:** 6000.3.16f1

## How to run it

1. Download `ProjectDeliverable_Final_Windows.zip` from the GitHub Release, unzip it and run `ProjectDeliverable_Final.exe`. Unity is not needed.
2. **Host:** in the menu, press **Create game**, write a name and press **Create**. Look up your IP with `ipconfig` and tell it to the other players.
3. **Other players:** press **Join game**, write a name and the host's IP, and press **Join**.
4. When at least one player is in the room, the host presses **Start** and everybody goes to the game.

To test on one PC, open the exe several times and join with `127.0.0.1`. The first time the exe runs, Windows asks to allow it through the firewall: accept it, or the other PC will not reach the host.

**Controls:** WASD / Arrow keys to move, F / Left click to shoot, Enter to chat, F1 to show the network overlay. Each player has 3 health, shown in a bar over its name. Taking the last health of a player gives the shooter a point and sends that player back to its spawn. Green health pickups appear in the arena: walk over one to get 1 health back. The first player to reach 3 points wins the round, and a new round starts 4 seconds later. The host's **End game** button closes the game for everybody, and a client's **Leave** button takes only that player out.

**To test the latency:** press F1 on each PC and move the simulator sliders (latency, jitter and loss of what that PC sends), or start each exe with `-latency 0.1 -jitter 0.03 -loss 0.1`. The buttons of the overlay turn each technique off and on.

**Command line options**, for quick tests:

| Option | What it does |
| --- | --- |
| `-autostart -name Host` | Opens the room as host |
| `-startwith 2` | With `-autostart`, presses Start when 2 players have joined |
| `-autojoin -ip 127.0.0.1 -name Anna` | Joins that room |
| `-port 9050` | The port of the room, on the host and on the clients |
| `-latency 0.1 -jitter 0.03 -loss 0.1` | Starts with the network simulator on (seconds, seconds, 0 to 1) |
| `-bot` | Test mode: your player moves and shoots by itself (see [Tests with a bad network](#tests-with-a-bad-network)) |
| `-testtime 60` | With `-bot`, writes the measures to the log and quits after 60 s |
| `-noprediction` `-noreconciliation` `-nointerpolation` `-nolagcomp` | Starts with that technique off, like the buttons of the overlay |

## Opening it in Unity

Open the repository folder with Unity 6000.3.16f1, or import `ProjectDeliverable_Final.unitypackage` (also in the GitHub Release) into another project:

1. Create a new project in Unity Hub with the **Universal 3D** template. A **Built-in Render Pipeline** project works too.
2. Check that the project has the **uGUI** (`com.unity.ugui`) and **Input System** (`com.unity.inputsystem`) packages. The Unity Hub templates already include both. In a completely empty project, add them from the Package Manager, and press **Yes** when Unity asks to enable the new Input System.
3. **Assets > Import Package > Custom Package**, and import everything. The TextMesh Pro essentials are included.
4. In **File > Build Profiles**, add the four scenes of `Assets/XJO/Scenes` to the scene list, with `S_Menu` first. The game loads its scenes by name, so they have to be in the list, even to play in the Editor.
5. Open `S_Menu` and press Play.

The materials use our own small shader, `XJO/SimpleLit`, so the game looks the same in URP and in the Built-in Render Pipeline.

## Scenes

All the scenes are in `Assets/XJO/Scenes`. **The main scene is `S_Menu`**, the first one in the build list.

| Scene | What it is |
| --- | --- |
| `S_Menu` | Main menu: create or join |
| `S_Create` / `S_Join` | Lobby and chat over TCP, host and client. The host has the Start button |
| `S_Game` | The game, over UDP. It is loaded by the host when Start is pressed and by each client when the START message arrives |

The lobby object (`LobbyServer` or `LobbyClient`) is kept alive with `DontDestroyOnLoad` when the game starts, so the game uses the same sockets as the lobby. `NetworkGame` finds it in `Start()`.

## What we send

The game runs at **20 ticks per second**, on the host and on the clients. Game data is binary, written with the `Serializer` (BinaryWriter / BinaryReader). Text is only used for the lobby, over TCP, and for the chat lines.

Every UDP packet, in both directions and `Hello` included, starts with the header of the delivery notification manager (Lab 8), and then one `MsgType` byte and the message:

```
[sequence 4][hasAcks 1]                      5 bytes, nothing to acknowledge
[sequence 4][hasAcks 1][start 4][count 1]   10 bytes, one range of acknowledged packets
[MsgType 1][the message]
```

| Type | Content | Size | Who sends it |
| --- | --- | --- | --- |
| `Text` (1) | TCP. A string: `JOIN:`, `CHAT:`, `PLAYERS:`, `START:`, `REFUSE:`, `LEAVE:`, `END:` | - | lobby and control messages |
| `Hello` (5) | player id and token | 1 + 8 bytes | the client, every 0.5 s until it is welcomed |
| `Welcome` (6) | `WelcomeDTO`: player id, network ID of your player | 1 + 8 bytes | the host, to each Hello |
| `Replication` (4) | the world, see [Replication manager](#replication-manager) | 9 + entries, up to 1200 bytes | the host, to each client, every tick |
| `Input` (10) | reliable channel of `PlayerInput`: number, x, z, rotation | 1 + 4 + 23 per input | each client, every tick |
| `Events` (7) | reliable channel of messages: `Shoot`, `Hit`, `Kill`, `Text` | 1 + 4 + 6 + message, per message | the host and the clients, every tick there is something to say |
| empty | only the header | 5 or 10 bytes | a client that has no player yet, every tick, so that its acks keep going |

The messages inside the events channel:

| Message | Content | Size | Who sends it |
| --- | --- | --- | --- |
| `Shoot` (3) | `ShootDTO`: player id, shooter's time, **shown tick**, x, y, z, dirX, dirZ | 1 + 32 bytes | a client that wants to shoot |
| `Hit` (8) | who was hit | 1 + 4 bytes | the host |
| `Kill` (9) | who got who | 1 + 8 bytes | the host |
| `Text` (1) | a chat line (to the host) or a chat line with the name of who wrote it (to the clients) | 1 + string | both |

Nothing from the network touches Unity from a network thread. The sockets and their threads are in `TcpLink`, `TcpAcceptor` and `UdpChannel`. Each receive thread puts whole messages in a `ConcurrentQueue`, and `Update()` reads and handles them on the main thread. A message that cannot be read is logged and dropped.

### TCP for the lobby, UDP for the game

- **Lobby and chat of the lobby over TCP.** This was the feedback of Deliverable 3, and we kept it. Each player has one TCP connection to the host. `JOIN`, `CHAT`, `PLAYERS`, `START`, `REFUSE`, `LEAVE` and `END` always arrive, in order, and if a player or the host closes the game, the connection breaks and the other side knows at once. Nothing in the lobby is time critical, so TCP's head-of-line blocking does not matter there.
- **The game over UDP, reliable where it must be.** `START` carries the player id and a random token. The client opens a UDP socket and sends `Hello` (id and token) every 0.5 s until the host answers `Welcome` with the network ID of its player. Now the host knows the UDP address of that player, in its `ClientProxy`. From then on, everything in the game is UDP: the world, the inputs, the shots, the hits and kills, and the chat in the game.
- **Virtual connection over UDP.** 5 seconds without UDP packets and the player is gone, on both sides, even if the TCP connection is still open.

### Acknowledgements (Lab 8)

`DeliveryNotificationManager`, one per connection: one in each `ClientProxy` on the host and one on each client.

- **Sending.** Each packet gets the next sequence number (an `int`, it never wraps) and waits "in flight" with the time it left. It also carries the oldest range of the other side's packets that arrived (start and count), and that range is crossed off.
- **Receiving.** A packet older than the newest one received is dropped, so the game never reads old data and it is never acknowledged. The others are noted as ranges, to be acknowledged in the next packets.
- **Success or failure.** A range that arrives confirms the packets it names, and the older packets still in flight were lost. A packet with no answer in 0.5 s is lost too (`ProcessTimedOutPackets`, every frame). The game is told with `onDeliverySuccess` and `onDeliveryFailure`.
- **Acks ride on the next packet.** Both sides send at least one packet every tick (the client an empty one if it has nothing to say), so an ack leaves at most 50 ms later and costs 5 bytes.
- **For free:** the round trip time (smoothed, 10 % per packet) and the loss, `dropped / (dropped + delivered)`, shown in the overlay. They replace the Ping / Pong of Deliverable 4.

### Reliable channels (Lab 8)

`ReliableChannel`, for what must arrive, every message, once and in order. Every tick, a channel packet carries all the messages that are not confirmed yet, oldest first (up to 32). The channel remembers the newest message in each packet: when that packet is acknowledged, that message and all the older ones are confirmed. A lost packet changes nothing, its messages are still in the list. The receiver handles each message id once and skips the copies.

| Channel | Direction | Messages |
| --- | --- | --- |
| Input | client to host | one `PlayerInput` per tick |
| Events | client to host | `Shoot` (a shot request), `Text` (a chat line) |
| Events | host to clients | `Hit` (who was hit), `Kill` (who got who), `Text` (a chat line with the name of who wrote it) |

### Replication manager

`ReplicationManagerServer` (host, **one per client**) and `ReplicationManagerClient` (clients), in `Assets/XJO/Scripts/Network`.

- **Passive replication.** The host simulates the world and the clients copy the result. The host is the authority for everything two players must agree on: positions, which objects exist, health, hits, points, rounds and the winner.
- **Marking.** The game calls `MarkCreate` when it spawns an object, `MarkDestroy` when it removes one, and `MarkUpdate` for the rest. There is one entry per network ID, and a Create or a Destroy wins over an Update. Every tick the host marks every networked object for Update on every manager.
- **Packets under 1200 bytes.** If the entries do not fit, another packet starts, with its own header and sequence number.
- **Remembering what each packet carried.** The manager notes which objects and which action each packet carried, with the sequence number the packet left with.
- **Lost packets.** When a packet fails, its Destroys are marked again, and its Creates and Updates too if the object still exists, so the next tick sends the state of now. An object destroyed since is skipped, its Destroy is on its way. When a packet arrives, its note is forgotten. The 1 s repeat of Deliverable 4 is gone. Each client has its own manager because each client loses different packets.
- **Joining.** When a client's `Hello` arrives, the host makes its manager and marks a Create for every networked object on it only.
- **The tick.** The header carries the host's tick, the same for every client. The interpolation uses it.
- **Every object writes and reads itself.** The manager only knows `NetObject`: its network ID, its type and its `Write` and `Read`. The type byte (`NetObjectType`) says which prefab the client instantiates.
- **Network IDs.** Only the host creates them, in its `LinkingContext` (1, 2, 3..., never reused). The clients register each object with the ID that comes in the packet.

```
[MsgType.Replication 1][tick 4][count 4]                  header, 9 bytes
  [network ID 4][action 1]                                 Destroy: 5 bytes
  [network ID 4][action 1][type 1][the object's fields]    Create and Update
```

| Object | Type | Fields | Bytes per entry |
| --- | --- | --- | --- |
| `NetPlayer` | 0 | player id, position, rotation, health, respawns, **last input applied** | 6 + 32 |
| `NetBullet` | 1 | position, direction, who shot it | 6 + 24 |
| `NetGameState` | 2 | round, winner, points of each player | 6 + 12 + 4 per player |
| `NetPickup` | 3 | position | 6 + 12 |

A packet with 4 players, the game state, 10 bullets and 2 pickups is 531 bytes, plus the 10 bytes of the header.

## Latency and jitter (Lab 9)

### The host decides, every player moves at once

- **Inputs, not positions.** Each client sends one numbered `PlayerInput` per tick (direction and facing) on the input channel. The host keeps them in a queue per client and applies **every one**, in order, with `Movement.Move`, and remembers the number of the last one it applied (`lastInput`, replicated with the player). The host's own player goes through the same function.
- **One input per tick, a steady speed.** With jitter or a loss, the inputs of a client do not reach the host one per tick: a tick gets none and the next one two. Applying them as they come moved that player in bursts, and the interpolation on the other screens showed those bursts faithfully. So the host applies one input per tick, and the spare one waits a tick in the queue. Only if more than 3 are waiting (after a long freeze) it applies two per tick until the queue is short again. Our tests measured that this took the frames where the others move at the wrong speed from about 25 % to 6-10 %.
- **One `Move` for both sides.** `Movement.Move` takes a position and an input and gives the new position, with a fixed step of one tick (no `Time.deltaTime`, no physics) and the arena limits. The client and the host run the same code with the same inputs, so they agree.
- **Client-side prediction.** The client applies its input at once (`PredictedPlayer.Predict`) and keeps it as pending. Your player moves when you press the key, not a round trip later.
- **Server reconciliation.** Each replicated state of your own player carries the last input the host applied. `PredictedPlayer.Reconcile` drops the inputs the host already applied, starts from the host's position and applies the pending ones again. If both sides agree, nothing moves. If the host disagrees (a respawn, the end of the round), the player goes where the host says, and the overlay counts it as a correction.
- **Smooth at any frame rate.** Your player is drawn between its predicted position of the last tick and the new one, at most one tick (50 ms) behind the prediction.
- **Shots are requests.** The host checks the cooldown (with the shooter's clock, so shots that arrive together after a loss are not refused), that the round is not over, and that the shot starts near the shooter. Then it creates the bullet, moves it, checks the hits and destroys it.

### The other players (entity interpolation)

- Each remote player keeps its states of the last second (20), each one with the tick of the packet it came in (`Interpolation`).
- The client has its own clock in host ticks, `RenderClock`. It runs by itself at 20 ticks per second and stays 2 ticks behind the newest state. It only jumps if it is more than 2 ticks off, after joining or a freeze.
- Every frame, each remote player is drawn at `At(ShownTick)`: between the two states around that tick. A lost state is skipped, and there is always a newer state to move towards. Jitter changes when packets arrive, not the speed of what we draw.
- Your own player is never interpolated, it is predicted.
- A respawn clears the states, so the player does not slide across the arena to its spawn.

### Lag compensation and tells

- A client draws the others about 2 ticks plus half a round trip in the past. Each shot carries the tick the shooter was drawing (`ShownTick`).
- The host keeps the last second of every player's positions, with the same `Interpolation`, filled every tick after the inputs are applied.
- Our shots are bullets that fly, not instant rays, so we adapted the rewind of the lab: each bullet remembers how many ticks in the past its shooter saw the others (`host tick - ShownTick`, at most 1 s), and every frame its hits are checked against the targets put back that many ticks in the past. So a bullet that touches a player on the shooter's screen also touches it on the host.
- A respawn clears the history, so a bullet cannot hit a player where it died.
- **Tell:** the nose of your player flashes at once when you shoot. Only the bullet and the result wait for the host. Hits and kills come back through the events channel.

### Which technique on which object, and why

| Object | Technique | Why |
| --- | --- | --- |
| Your own player | Prediction and reconciliation, drawn between the last two ticks | You steer it, so the client knows its inputs and can apply them at once. The host still decides, and the replay hides its delay |
| Other players | Interpolation, 2 ticks behind the newest state | Their inputs are not known, so they cannot be predicted. Drawing them in the past is smooth with loss and jitter |
| Bullets | Simulated on every client, corrected if they are more than 1 unit away | Nobody steers them: they fly in a straight line at a known speed, so every PC can move them between two packets |
| Pickups, the game state | Nothing | They do not move |
| Shots | Lag compensation on the host, and the nose flash as a tell | You aim at the others where you see them, in the past. The host checks the hit there |

## How we make sure the important messages arrive

| What happens | What we do |
| --- | --- |
| An Update is lost | Its objects are marked again, and the next tick sends their state of now |
| A Create or a Destroy is lost | It is marked again for the next tick until it arrives, so no object is missing and no ghost stays |
| An old packet arrives after a newer one | The header drops it, so nothing jumps back |
| An input is lost | The input channel sends it again until it arrives, and the host applies every input once, in order |
| A shot, a hit, a kill or a chat line is lost | The events channel sends it again until it arrives, and it is handled once |
| An ack is lost | The packet counts as lost after 0.5 s, and its information is sent again |
| The other side stops answering | Its packets fail after 0.5 s, and after 5 s without packets the player is gone |

## Extras

- **Chat in the game**, over the events channel. Press Enter, write, and press Enter again. The host adds the name of who wrote it.
- **Health, hit flash and kill message.** Each player has 3 health and a health bar over its name, and flashes white when it is hit. A kill shows "Anna got Bob" at the top. Both come from the `Hit` and `Kill` events.
- **Health pickups.** Every 6 seconds the host creates a pickup on a free point of `PickupPoints`, away from the players (at most 2 at once). The host checks who walks over it, gives the health and destroys it.
- **More than 2 players:** up to 8, one per spawn point. Each player has its own color, spawn point and name over its head.
- **Leaving and lost players:** a player that leaves, or stops sending for 5 seconds, is destroyed through replication. If the host leaves or disappears, the clients go back to the menu.

## Debug overlay (F1)

- Packets and bytes per second in each direction, and the number of networked objects.
- On the host, one line per client: object, address, **RTT, loss**, and time since its last packet. On a client, its own **RTT and loss**.
- On a client: **prediction** (on or off, inputs pending, corrections, not counting respawns) and **interpolation** (on or off, how many ticks behind the newest state it draws).
- One line per player with its network ID, health and position, and the network ID over every player, bullet and pickup.
- Sliders for the network simulator: latency (0 to 0.5 s), jitter (0 to 0.1 s) and loss (0 to 50 %) of what this PC sends.
- Buttons to turn each technique off and on: **Prediction**, **Reconciliation** and **Interpolation** on a client, **Lag compensation** on the host. Turning one off shows what it fixes. And a Disconnect / End game button.

## Tests with a bad network

The network simulator is in the build, inside `UdpChannel`, so every UDP packet goes through it, on the host and on the clients. The sliders change what that PC sends, so we set the same values on both sides: each packet crosses the bad network once in each direction. The deliverable is tested with **100 ms of latency, 30 ms of jitter and 10 % loss** on both sides.

**How we measured it.** The build has a test mode (`-bot`): the player moves by itself (a random direction every 0.5 to 2 s, sometimes stopping) and the clients shoot at the nearest player. A bot aims where its bullet meets the target **as its own screen draws it** (the interpolated position, moving at the speed it is drawn), so every shot looks right on the shooter's screen. We ran a host and two clients (the exe, on one PC, `-batchmode -nographics`) for 60 s per test, with the same simulator values on the three. Each client writes its numbers to its log, and the host counts the shots it accepted and the bullets that hit. For example, the main test:

```
ProjectDeliverable_Final.exe -batchmode -nographics -logFile host.log -autostart -name Host -startwith 2 -bot -testtime 68 -latency 0.1 -jitter 0.03 -loss 0.1
ProjectDeliverable_Final.exe -batchmode -nographics -logFile c1.log -autojoin -ip 127.0.0.1 -name Anna -bot -testtime 60 -latency 0.1 -jitter 0.03 -loss 0.1
ProjectDeliverable_Final.exe -batchmode -nographics -logFile c2.log -autojoin -ip 127.0.0.1 -name Bob -bot -testtime 60 -latency 0.1 -jitter 0.03 -loss 0.1
```

What each column means:

- **RTT / loss:** what the overlay of the clients shows (the delivery notification manager).
- **Own player reacts in:** from the first input after a stop to the first frame your player moves on your screen.
- **Other players at the wrong speed:** frames where another player is drawn frozen while it is moving, or at a speed 50 % off its real speed (6 units/s), out of all the frames where it moves.
- **Shots that looked right and counted:** bullets that hit on the host, out of the shots the host accepted. The misses left are mostly targets that turned while the bullet flew.
- **Corrections:** times the host disagreed with the prediction of your player, per client and minute, not counting respawns.

| On each side | RTT / loss in the overlay | Own player reacts in | Other players at the wrong speed | Shots that looked right and counted | Corrections per minute |
| --- | --- | --- | --- | --- | --- |
| Perfect network | 50 ms / 0 % | 17 ms (one frame) | 2.5 % | 62 of 69 (90 %) | 2 and 5 |
| **100 ms latency, 30 ms jitter, 10 % loss** | 240-260 ms / 30-33 % | 17-20 ms | 6.5 % and 10.6 % | 60 of 81 (74 %) | 14 and 17 |
| 100 ms latency, 30 ms jitter | 270-285 ms / 17-19 % | 17-18 ms | 5.4 % and 6.1 % | 57 of 74 (77 %) | 16 and 26 |
| 200 ms latency | 420-435 ms / 0 % | 17-19 ms | 1.6 % and 1.7 % | 54 of 73 (74 %) | 25 and 33 |
| 30 % loss | 50 ms / 50-52 % | 18 ms | 5.9 % and 6.2 % | 64 of 76 (84 %) | 10 and 10 |

- **Your player reacts at once** in every test, in the first frame (17 ms at 60 FPS), whatever the latency.
- **The RTT** is the latency both ways plus up to one tick (50 ms), because an ack waits for the next packet of the other side.
- **The loss in the overlay reads higher than the slider,** as Lab 8 said: a lost ack looks like a lost packet, so 10 % each way is about 19 %, and with jitter the header also drops the packets that arrive after a newer one.
- **Most corrections are one or two ticks of movement (0.3 to 0.6 units),** at the end of a round: the client keeps predicting until it knows the round is over. The biggest ones we saw (2 to 3.6 units) are respawns that land less than 4 units away, which our counter does not tell apart.
- **No exceptions** in any of the logs, and the game kept going in every test.

What each technique fixes, with 100 ms latency, 30 ms jitter and 10 % loss, starting the clients (or the host, for lag compensation) with that technique off:

| Turned off | What we measured | With everything on |
| --- | --- | --- |
| Prediction | Your player reacts in 220-300 ms, a round trip later | 17-20 ms |
| Reconciliation | 350-410 corrections per minute: every answer of the host pulls your player back, up to 2.4 units | 14-17 per minute |
| Interpolation | The others are drawn at the wrong speed in 33-36 % of the frames: they move in steps, and stop and jump after a loss | 6.5-10.6 % |
| Lag compensation | 37 of 88 shots that looked right counted (42 %) | 60 of 81 (74 %) |

We also measured the game before the input queue of the host (one input per tick, see [The host decides, every player moves at once](#the-host-decides-every-player-moves-at-once)): with 100 ms latency, 30 ms jitter and 10 % loss, the others were drawn at the wrong speed in 25 % of the frames, and with only jitter or only 30 % loss, in 19 to 25 %. With the queue it is about 6 %.

## Known bugs

- **A long freeze speeds a player up for a moment.** After a freeze of more than 3 ticks, the host applies two inputs per tick until the queue is short again, so on the other screens that player moves twice as fast for a moment. A modified client that sends two inputs per tick could also move up to twice as fast.
- **Packets out of order are dropped.** The header drops any packet older than the newest one received. With jitter, a packet sent in the same tick as another (for example the events after the replication) can be dropped. What must arrive is sent again, but the loss in the overlay reads higher than the simulator's slider.
- **A small correction at the end of a round.** The client keeps predicting until it knows the round is over, half a round trip after the host stopped the players, and then goes back to where the host stopped it.
- **A small step on a correction.** When the host disagrees, the drawn player goes from its old position of the last tick to the corrected one in one tick.
- **The rotation of the other players** is not in the interpolation buffer. It turns smoothly towards the newest one, so it can be a little ahead of the position.
- **The shot cooldown uses the shooter's clock.** A modified client could fake it.
- **Events while loading.** An event that arrives in the first moments, while a client is still loading the game scene, is lost (a hit flash, a kill message or a chat line). Health and points are in the state, so they are always right.

## Limitations

Not bugs, but things the game does not do.

- **Your own bullet appears late.** The host creates the bullets, so the shooter sees its bullet a round trip later, already a little ahead. The nose flash shows the shot at once.
- **The full world every tick.** Every object is sent 20 times a second, even if it did not change. It is fine for this game, but it grows with the number of objects.
- **No joining a game that has started.** The lobby refuses it, even though the replication would send the new player the whole world.

## What changed since Deliverable 4

- **Acknowledgements on every packet** (`DeliveryNotificationManager`), with the RTT and the loss in the overlay. Ping and Pong are gone.
- **Reliable replication.** One replication manager per client, which marks again what was lost instead of repeating every Create and Destroy for 1 s.
- **Reliable channels.** Shots no longer go 3 times: they go on the events channel until they arrive, so no shot is lost. Hits and kills are events from the host, and the hit flash and the kill message come from them.
- **The host decides the movement.** Clients send numbered inputs instead of their position, and the host moves every player with the same `Movement.Move`, one input per tick. The movement check of Deliverable 4 is not needed any more: a client can only send a direction, so it cannot teleport or fly.
- **Prediction and reconciliation** for your own player, **interpolation** for the others, **lag compensation** for the shots, and the **tell** of the shot.
- **Hits are decided where the shooter saw the target**, not where the host sees it now.
- **Chat in the game**, over the events channel.
- **No jump.** It is a top-down shooter, and it keeps the movement simple to predict.
- **The tick is 20 per second for real.** Before, the timer started again from 0 and lost the leftover time, so it ticked about 15 times a second at 60 FPS.
- **A test mode with bots** (`-bot`, `-testtime`), to measure the game with the simulator on, and the results below.
- New files: `DeliveryNotificationManager`, `ReliableChannel`, `PlayerInput`, `Interpolation` (with `RenderClock`), `Movement`, `PredictedPlayer` and `NetworkGameTest`. `TransformDTO` is gone.

## Who did what

| Member | This deliverable (latency and jitter) | Earlier deliverables |
| --- | --- | --- |
| **Víctor Cárdenas Hormigo** | Replication over acknowledgements: one `ReplicationManagerServer` per client, the note of what each packet carried and the re-marking of a lost packet (`HandleDeliveryFailure`), the late joiner. The host's tick in the replication header. Entity interpolation of the other players: `Interpolation`, `RenderClock` and the respawn that clears the states. README, build and Unity package. | Project organization (`Assets/XJO`). World state replication: `NetObject`, the linking context, the replication managers. The host and client structure of `NetworkGame`, `NetPlayer` and `NetGameState`. |
| **Marc Amo Mateu** | The events channel: `ReliableChannel`, with the shots as requests on it, and the `Hit` and `Kill` events of the host (the hit flash and the kill message come from them). Lag compensation: the history of every player on the host and the rewind of each bullet to the tick its shooter saw. The tell of the shot. The chat in the game. | Shots as requests, and the bullets created, moved and destroyed by the host (`NetBullet`). Hits, health, points and rounds. |
| **Noa Pont** | Your own player: `PlayerInput`, one `Movement.Move` for both sides, the input channel, the host applying every input once (one per tick), `PredictedPlayer` (client-side prediction and server reconciliation) and the corrections. The overlay lines and buttons to turn each technique off and on. The test mode with bots and the tests with a bad network. | The network simulator and the debug overlay (Lab 6). Health bars, the hit flash and the kill message. Health pickups (`NetPickup`), and the spawn points, pickup points, name labels and health bars in the scene. |
| **Pau González** | Acknowledgements: `DeliveryNotificationManager` and its header on every UDP packet, Hello included, one per connection (in `ClientProxy` and on the client). Sending at least one packet per tick, the empty packet, and the deadline of 0.5 s. The RTT and the loss in the overlay instead of Ping and Pong. | TCP for the lobby and the chat and UDP for the game. `TcpLink`, `TcpAcceptor`, `UdpChannel` and `ClientProxy`. The Hello / Welcome handshake and timeouts. Refused names, full rooms and the port-in-use error. Command line options. |
