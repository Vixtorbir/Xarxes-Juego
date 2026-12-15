# XJO - Project Deliverable: Final

Multiplayer arena shooter made for Xarxes per a Jocs Online. The players meet in a lobby over TCP, the host presses Start, and the game runs over UDP. The host owns the world and replicates it to the clients. In this deliverable every UDP packet is acknowledged, what must arrive always arrives (Lab 8), and the game hides the latency with prediction, reconciliation, interpolation and lag compensation (Lab 9). It is a top-down shooter: you move with the keys, aim with the mouse and hide behind the cover of a 50 x 50 map.

**Group:** Víctor Cárdenas Hormigo, Marc Amo Mateu, Noa Pont, Pau González

**Unity version:** 6000.3.16f1

**GitHub Release:** `ProjectDeliverable_Final_Windows.zip` (the build) and `ProjectDeliverable_Final.unitypackage`.

## How to play

1. Unzip `ProjectDeliverable_Final_Windows.zip` and run `ProjectDeliverable_Final.exe`. Unity is not needed.
2. **Host:** press **Create game**, write a name and press **Create**. Tell your IP (`ipconfig`) to the others.
3. **Other players:** press **Join game**, write a name and the host's IP, and press **Join**.
4. The host presses **Start**.

To play on one PC, open the exe several times and join with `127.0.0.1`. The first time, allow the exe through the Windows firewall, or the other PCs will not reach the host.

**Controls:** WASD / arrows to move, the mouse to aim, left click / F to shoot towards the crosshair, Enter to chat, F1 for the network overlay. The camera follows your player.

**Rules:** crates, barrels and rocks stop players and bullets: use them as cover. Each player has 3 health. The last hit gives the shooter a point and sends the target back to its spawn. Pink pickups give 1 health back. The first to 3 points wins the round, and a new round starts 4 s later. The host's **End game** closes the game for everybody, a client's **Leave** only for that player.

**Command line options:**

| Option | What it does |
| --- | --- |
| `-autostart -name Host` | Opens the room as host |
| `-startwith 2` | With `-autostart`, presses Start when 2 players have joined |
| `-autojoin -ip 127.0.0.1 -name Anna` | Joins that room |
| `-port 9050` | Port of the room, on the host and on the clients |
| `-latency 0.1 -jitter 0.03 -loss 0.1` | Starts with the network simulator on (seconds, seconds, 0 to 1) |
| `-bot` | Test mode: your player moves and shoots by itself |
| `-testtime 60` | With `-bot`, writes the measures to the log and quits after 60 s |
| `-noprediction` `-noreconciliation` `-nointerpolation` `-nolagcomp` | Starts with that technique off |

## Opening it in Unity

Open the repository folder with Unity 6000.3.16f1, or import `ProjectDeliverable_Final.unitypackage` into a new project:

1. Create a project with the **Universal 3D** template (Built-in works too). It needs **uGUI** and **Input System**, which the templates already include.
2. **Assets > Import Package > Custom Package** and import everything (TextMesh Pro essentials included).
3. In **File > Build Profiles**, add the four scenes of `Assets/XJO/Scenes`, with `S_Menu` first. The game loads the scenes by name, so they must be in the list, even in the Editor.
4. Open `S_Menu` and press Play.

| Scene | What it is |
| --- | --- |
| `S_Menu` | **Main scene.** Create or join |
| `S_Create` / `S_Join` | Lobby and chat over TCP, host and client |
| `S_Game` | The game over UDP |

The lobby object (`LobbyServer` / `LobbyClient`) stays alive with `DontDestroyOnLoad`, so the game uses the same sockets. The materials use our own shaders, so the game looks the same in URP and Built-in: `XJO/SimpleLit` (a color and an optional texture, lit by a warm sun and the sky) and `XJO/BlobShadow` (a soft dark spot on the floor under every player, piece of cover and tree). The two textures in `Assets/XJO/Textures` (the ground and the shadow) are ours.

The models of the map and the gun are from Kenney's [Survival Kit](https://kenney.nl/assets/survival-kit) and [Blaster Kit](https://kenney.nl/assets/blaster-kit), in `Assets/XJO/Models/Kenney`. They are CC0 (public domain), and each folder keeps its `License.txt`.

## The map

- **50 x 50 units** (`Movement.ArenaSize` 25), fenced with a wooden palisade. The palisade, the invisible walls under it (2.5 units high) and `Movement.Move` keep the players inside.
- **The cover is the `Arena` prefab** (`Assets/XJO/Prefabs/Map`), placed in `S_Game`. It is kept simple: 33 pieces, small groups of wooden crates with a barrel, and rocks, with a big rock in the centre. Outside the fence there is a darker grass and a forest, so the edge never shows an empty background. The same quarter is repeated 4 times, turned 90 degrees each time, so every spawn has the same cover. Each piece is a prefab of `Prefabs/Map` and can be moved by hand.
- **8 spawn points** (the corners and the middle of each side, facing the centre) and **16 pickup points**, with up to 4 pickups at once. In a game of 2, the players start in opposite corners.
- **The camera follows your player** from above and a little behind.
- **Cover in the movement.** Each piece has a `BoxCollider` and an `Obstacle`. At the start, `Movement.SetObstacles` keeps all the boxes, sorted by position, so the list is the same on every PC. `Movement.Move` moves the player (a circle of radius 0.5) one axis at a time and pushes it out of any box, so it stops at a wall and slides along it. No physics.
- **The prediction knows the cover**, because the host and the clients run the same `Movement.Move`. Walking into a wall causes no correction: in a 40 s test with bots on this map, with 100 ms latency, 30 ms jitter and 10 % loss, there was none.
- **Bullets stop at the cover.** The host destroys a bullet that enters a box, before checking the hits, and the clients hide it at once. The cover never moves, so the lag compensation does not rewind it.
- **Aiming.** Your player turns towards the point of the floor under the mouse, and a crosshair replaces the cursor. The keys move it in fixed screen directions, so you can walk one way and shoot another. No message changed: the facing was already in `PlayerInput` and the shot already carried its direction.

## Network

- **Lobby over TCP.** `JOIN`, `CHAT`, `PLAYERS`, `START`, `REFUSE`, `LEAVE` and `END` always arrive in order, and a closed connection is noticed at once.
- **Game over UDP, 20 ticks per second.** `START` gives each client an id and a token. The client sends `Hello` every 0.5 s until the host answers `Welcome`. 5 s without packets and the player is gone.
- **Binary data** with the `Serializer`. The sockets run on their own threads and put whole messages in a `ConcurrentQueue`. `Update()` handles them on the main thread.

Every UDP packet starts with the ack header, then the message:

```
[sequence 4][hasAcks 1]                     5 bytes
[sequence 4][hasAcks 1][start 4][count 1]   10 bytes, with a range of acks
[MsgType 1][the message]
```

| Message | Content | Sent by |
| --- | --- | --- |
| `Hello` (5) | player id, token | client, until welcomed |
| `Welcome` (6) | player id, network ID of its player | host |
| `Replication` (4) | the world (see below), up to 1200 bytes | host, every tick |
| `Input` (10) | reliable channel of `PlayerInput`: number, x, z, rotation | client, every tick |
| `Events` (7) | reliable channel: `Shoot`, `Hit`, `Kill`, `Text` (chat) | both, when there is something |
| empty | only the header, to keep the acks going | client with no player yet |

### Acknowledgements (Lab 8)

`DeliveryNotificationManager`, one per connection (in each `ClientProxy` and on each client).

- Each packet gets a sequence number and carries the next range of the other side's packets that arrived.
- A packet older than the newest received is dropped.
- A packet named in a range is delivered. One skipped by a range, or without an answer in **0.5 s**, is lost. The game hears it through `onDeliverySuccess` / `onDeliveryFailure`.
- Both sides send at least one packet per tick, so an ack leaves at most 50 ms later.
- The **RTT** and the **loss** are shown in the overlay. They replace the Ping / Pong of Deliverable 4.

### Reliable channels

`ReliableChannel` sends every unconfirmed message (up to 32) each tick until the packet that carried it is acknowledged. The receiver handles each message once and in order.

| Channel | Direction | Messages |
| --- | --- | --- |
| Input | client to host | one `PlayerInput` per tick |
| Events | client to host | `Shoot`, `Text` |
| Events | host to clients | `Hit`, `Kill`, `Text` with the writer's name |

### Replication

`ReplicationManagerServer` (on the host, **one per client**) and `ReplicationManagerClient`.

- The host simulates and decides everything players must agree on: positions, objects, health, hits, points, rounds. The clients copy it.
- `MarkCreate`, `MarkUpdate` and `MarkDestroy` per network ID. Every tick every object is marked for Update.
- The header carries the host's **tick**, used by the interpolation.
- Each manager remembers what each packet carried. If the packet is lost, its Destroys are marked again, and its Creates and Updates too if the object still exists, so the next tick sends the current state. Each client has its own manager because each one loses different packets.
- A client that joins gets a Create of every object, only on its manager.
- Only the host creates network IDs (`LinkingContext`, never reused).

```
[Replication 1][tick 4][count 4]                header, 9 bytes
  [network ID 4][action 1]                      Destroy
  [network ID 4][action 1][type 1][fields]      Create / Update
```

| Object | Fields | Bytes |
| --- | --- | --- |
| `NetPlayer` | player id, position, rotation, health, respawns, last input applied | 6 + 32 |
| `NetBullet` | position, direction, shooter | 6 + 24 |
| `NetGameState` | round, winner, points | 6 + 12 + 4 per player |
| `NetPickup` | position | 6 + 12 |

## Latency and jitter (Lab 9)

| Object | Technique | Why |
| --- | --- | --- |
| Your player | Prediction and reconciliation | You steer it, so the client knows its inputs |
| Other players | Interpolation, 2 ticks behind | Their inputs are unknown; drawing them in the past is smooth with loss and jitter |
| Bullets | Simulated on every client, corrected if more than 1 unit off | They fly straight at a known speed |
| Pickups, game state | Nothing | They do not move |
| Cover | Nothing on the network: it is in the scene, and `Movement.Move` uses it on every PC | It never moves |
| Shots | Lag compensation and a tell | You aim where you see the others, in the past |

- **Inputs, not positions.** Each client sends one numbered input per tick. The host applies each one once, in order, with `Movement.Move`, the same function the client uses (fixed step, no physics). It applies one per tick, two if more than 3 are waiting, so jitter does not move players in bursts.
- **Prediction.** The client applies its input at once (`PredictedPlayer`) and keeps it as pending.
- **Reconciliation.** Each state of your player carries the last input the host applied. The client starts from the host's position and applies the pending inputs again. Your player is drawn between the last two predicted ticks.
- **Interpolation.** Each remote player keeps its last second of states (position and facing) with their tick. `RenderClock` draws them 2 ticks behind the newest state. A respawn clears the states, so nobody slides across the arena.
- **Lag compensation.** Each shot carries the tick the shooter was drawing. The host keeps the last second of every player's positions, and each bullet checks its hits against the targets rewound to that tick (our bullets fly, so the rewind is per bullet).
- **Tell.** The gun of your player flashes when you shoot. Hits and kills come back as events.
- **Shots are requests.** The host checks the cooldown (with the shooter's clock), that the round is not over and that the shot starts near the shooter.

## How the important messages arrive

| What happens | What we do |
| --- | --- |
| An Update is lost | Its objects are marked again and the next tick sends their current state |
| A Create or Destroy is lost | Marked again until it arrives: no missing objects, no ghosts |
| An old packet arrives late | The header drops it |
| An input, shot, hit, kill or chat line is lost | Its reliable channel sends it again, and it is handled once |
| An ack is lost | The packet counts as lost after 0.5 s and its data is sent again |
| The other side stops answering | After 5 s the player is gone |

## Debug overlay (F1)

- Packets and bytes per second each way, and number of networked objects.
- RTT and loss: per client on the host, your own on a client.
- On a client: prediction (inputs pending, corrections) and interpolation (ticks behind).
- Network ID, health and position of every object.
- Simulator sliders: latency (0-0.5 s), jitter (0-0.1 s) and loss (0-50 %) of what this PC sends.
- Buttons to turn **Prediction**, **Reconciliation**, **Interpolation** (client) and **Lag compensation** (host) on and off, and Disconnect / End game.

## Tests with a bad network

The simulator is inside `UdpChannel` and changes what that PC sends, so we set the same values on every PC. The game is tested with **100 ms latency, 30 ms jitter and 10 % loss** on every side.

We used the test mode (`-bot`): the player moves randomly and the clients shoot at the nearest player, aiming where their own screen draws it. A host and two clients ran 60 s per test, for example:

```
ProjectDeliverable_Final.exe -batchmode -nographics -logFile host.log -autostart -name Host -startwith 2 -bot -testtime 68 -latency 0.1 -jitter 0.03 -loss 0.1
ProjectDeliverable_Final.exe -batchmode -nographics -logFile c1.log -autojoin -ip 127.0.0.1 -name Anna -bot -testtime 60 -latency 0.1 -jitter 0.03 -loss 0.1
```

- **Reacts in:** time from a key press to your player moving on screen.
- **Wrong speed:** frames where another player is drawn frozen or 50 % off its real speed.
- **Shots counted:** hits on the host out of the shots it accepted (all of them looked right on the shooter's screen).
- **Corrections:** times per minute the host disagreed with your prediction, without respawns.

| Network on each side | RTT / loss in overlay | Reacts in | Wrong speed | Shots counted | Corrections / min |
| --- | --- | --- | --- | --- | --- |
| Perfect | 50 ms / 0 % | 17 ms | 2.5 % | 62 of 69 (90 %) | 2 and 5 |
| **100 ms, 30 ms jitter, 10 % loss** | 240-260 ms / 30-33 % | 17-20 ms | 6.5 % and 10.6 % | 60 of 81 (74 %) | 14 and 17 |
| 100 ms, 30 ms jitter | 270-285 ms / 17-19 % | 17-18 ms | 5.4 % and 6.1 % | 57 of 74 (77 %) | 16 and 26 |
| 200 ms | 420-435 ms / 0 % | 17-19 ms | 1.6 % and 1.7 % | 54 of 73 (74 %) | 25 and 33 |
| 30 % loss | 50 ms / 50-52 % | 18 ms | 5.9 % and 6.2 % | 64 of 76 (84 %) | 10 and 10 |

With 100 ms latency, 30 ms jitter and 10 % loss, turning one technique off:

| Off | Result | With everything on |
| --- | --- | --- |
| Prediction | Your player reacts in 220-300 ms | 17-20 ms |
| Reconciliation | 350-410 corrections per minute | 14-17 |
| Interpolation | Others at the wrong speed in 33-36 % of frames | 6.5-10.6 % |
| Lag compensation | 37 of 88 shots counted (42 %) | 60 of 81 (74 %) |

- Your player always reacts in the first frame, whatever the latency.
- The RTT is the latency both ways plus up to one tick, because an ack waits for the next packet.
- The overlay loss reads higher than the slider: a lost ack looks like a lost packet, and late packets are dropped.
- Most corrections are small (0.3-0.6 units) and happen at the end of a round.
- Applying one input per tick took the wrong-speed frames from about 25 % to about 6 %.
- No exceptions in any log.

## Known bugs and limitations

- After a long freeze the host applies two inputs per tick for a moment, so that player moves faster on the other screens. A modified client could abuse it, and could also fake the shot cooldown (it uses the shooter's clock).
- Packets out of order are dropped, so the overlay loss reads higher than the simulator.
- A small correction at the end of a round, and a one-tick step when the host corrects your player.
- An event that arrives while a client is still loading the game scene is lost (a flash, a kill message or a chat line). Health and points are always right.
- Your own bullet appears a round trip late, because the host creates it. The gun flash shows the shot at once.
- The cover is flat: seen from above every piece is a box, so a barrel stops a bullet like a big rock.
- The test bots do not walk around the cover and only shoot at players closer than 6 units. The results of [Tests with a bad network](#tests-with-a-bad-network) were measured on the first arena (18 x 18, no cover). On the new map (a host and two bots, 40 s, 100 ms latency, 30 ms jitter, 10 % loss) there was still no correction and your player reacted in 17 ms, but the wrong-speed frames rose to about 12 %, probably because a bot that walks into the cover stops or slides, and the test counts that as a wrong speed.
- The whole world is sent every tick, even objects that did not change.
- Nobody can join a game that has started.

## What changed since Deliverable 4

- Acks on every packet, with RTT and loss in the overlay instead of Ping / Pong.
- One replication manager per client that resends what was lost, instead of repeating Creates and Destroys for 1 s.
- Reliable channels for inputs and events. Shots are no longer sent 3 times; hits and kills are events.
- Clients send inputs, not positions, so a client cannot teleport. No jump, to keep the movement easy to predict.
- Prediction, reconciliation, interpolation, lag compensation and the shot tell.
- Chat in the game.
- A real 20 ticks per second (before, the timer lost the leftover time).
- Test mode with bots.
- Aim with the mouse, with a crosshair, and the facing of the others interpolated.
- A 50 x 50 map with cover from the Kenney kits, a wooden palisade, a forest around it, soft shadows and a warmer light, 8 spawns, 16 pickup points and a camera that follows your player.
- Cover in `Movement.Move` on every PC, and bullets that stop at the cover.
- A gun for the players instead of the nose, which flashes when you shoot.
- New files: `DeliveryNotificationManager`, `ReliableChannel`, `PlayerInput`, `Interpolation`, `Movement`, `PredictedPlayer`, `NetworkGameTest`, `Obstacle`, the prefabs of `Prefabs/Map` (with `Arena`) and the models of `Models/Kenney`. `TransformDTO` is gone.

## Who did what

| Member | This deliverable | Earlier deliverables |
| --- | --- | --- |
| **Víctor Cárdenas Hormigo** | Replication over acks: one `ReplicationManagerServer` per client, resending what a lost packet carried, the late joiner. The host's tick in the header. Interpolation of the other players (`Interpolation`, `RenderClock`). Gameplay: aiming with the mouse, the 50 x 50 map with cover (Kenney models, `Obstacle`, cover in `Movement.Move`), the camera that follows your player, the shadows and the light. README, build and Unity package. | Project organization. World state replication: `NetObject`, linking context, replication managers, `NetworkGame`, `NetPlayer`, `NetGameState`. |
| **Marc Amo Mateu** | The events channel (`ReliableChannel`) with the shots, hits and kills. Lag compensation. The shot tell and the chat in the game. | Shots as requests and bullets on the host (`NetBullet`). Hits, health, points and rounds. |
| **Noa Pont** | Your own player: `PlayerInput`, `Movement.Move`, the input channel, the host applying one input per tick, prediction and reconciliation. The overlay buttons for each technique, the test mode with bots and the tests with a bad network. | Network simulator and debug overlay. Health bars, hit flash, kill message, health pickups and the scene setup. |
| **Pau González** | Acks: `DeliveryNotificationManager` and its header on every UDP packet, at least one packet per tick, the 0.5 s deadline, and RTT and loss in the overlay instead of Ping / Pong. | TCP lobby and UDP game: `TcpLink`, `TcpAcceptor`, `UdpChannel`, `ClientProxy`. Hello / Welcome, timeouts, refused names and full rooms, command line options. |
