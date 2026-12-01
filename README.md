# XJO - Project Deliverable: world state replication

Multiplayer arena game made for Xarxes per a Jocs Online. It starts from our Deliverable 3 game: the players meet in a lobby with a chat over TCP, the host presses Start, and everybody moves, jumps and shoots over UDP. The host owns the world and replicates it to every client with a replication manager (Labs 6 and 7).

**Group:** Víctor Cárdenas Hormigo, Marc Amo Mateu, Noa Pont, Pau González

**Unity version:** 6000.3.16f1

## How to run it

1. Download `ProjectDeliverable_WorldStateReplication_Windows.zip` from the GitHub Release, unzip it and run `ProjectDeliverable_WorldStateReplication.exe`. Unity is not needed.
2. **Host:** in the menu, press **Create game**, write a name and press **Create**. Look up your IP with `ipconfig` and tell it to the other players.
3. **Other players:** press **Join game**, write a name and the host's IP, and press **Join**.
4. When at least one player is in the room, the host presses **Start** and everybody goes to the game.

To test on one PC, open the exe several times and join with `127.0.0.1`. The first time the exe runs, Windows asks to allow it through the firewall: accept it, or the other PC will not reach the host.

**Controls:** WASD / Arrow keys to move, Space to jump, F / Left click to shoot, F1 to show the network overlay. Each player has 3 health, shown in a bar over its name. Taking the last health of a player gives the shooter a point and sends that player back to its spawn. Green health pickups appear in the arena: walk over one to get 1 health back. The first player to reach 3 points wins the round, and a new round starts 4 seconds later. The host's **End game** button closes the game for everybody, and a client's **Leave** button takes only that player out.

The lobby and the chat go over TCP and the game over UDP, in the same flow. There is no separate TCP lobby any more.

**Command line options**, for quick tests:

| Option | What it does |
| --- | --- |
| `-autostart -name Host` | Opens the room as host |
| `-startwith 2` | With `-autostart`, presses Start when 2 players have joined |
| `-autojoin -ip 127.0.0.1 -name Anna` | Joins that room |
| `-latency 0.2 -jitter 0.03 -loss 0.1` | Starts with the network simulator on (seconds, seconds, 0 to 1) |

## Opening it in Unity

Open the repository folder with Unity 6000.3.16f1, or import `ProjectDeliverable_WorldStateReplication.unitypackage` (also in the GitHub Release) into another project:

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

Every message starts with one `MsgType` byte. Game data is binary, written with the `Serializer` (BinaryWriter / BinaryReader). Text is only used for the lobby and the chat, over TCP.

| Type | Content | Size | Who sends it |
| --- | --- | --- | --- |
| `Text` (1) | TCP. A string: `JOIN:`, `CHAT:`, `PLAYERS:`, `START:`, `REFUSE:`, `LEAVE:`, `END:` | - | lobby and control messages |
| `Transform` (2) | `TransformDTO`: network ID, sequence, respawns, x, y, z, rotationY | 1 + 28 bytes | each client, its own player, 20 times a second |
| `Shoot` (3) | `ShootDTO`: player id, shot id, x, y, z, dirX, dirZ | 1 + 28 bytes | a client that wants to shoot, 3 copies |
| `Replication` (4) | the world, see [Replication manager](#replication-manager) | 9 + entries, up to 1200 bytes | the host, 20 times a second |
| `Hello` (5) | player id and token | 1 + 8 bytes | the client, until it is welcomed |
| `Welcome` (6) | `WelcomeDTO`: player id, network ID of your player | 1 + 8 bytes | the host, to each Hello |
| `Ping` (7) / `Pong` (8) | the client's time and its last ping / the same time sent back | 1 + 8 / 1 + 4 bytes | the client every second / the host |

Nothing from the network touches Unity from a network thread. The sockets and their threads are in `TcpLink`, `TcpAcceptor` and `UdpChannel`. Each receive thread puts whole messages in a `ConcurrentQueue`, and `Update()` reads and handles them on the main thread. A message that cannot be read is logged and dropped.

### TCP for the lobby, UDP for the game

- **Lobby and chat over TCP.** Each player has one TCP connection to the host. `JOIN`, `CHAT`, `PLAYERS`, `START`, `REFUSE`, `LEAVE` and `END` always arrive, in order, and if a player or the host closes the game, the connection breaks and the other side knows at once.
- **The game over UDP.** `START` carries the player id and a random token. The client opens a UDP socket and sends `Hello` (id and token) every 0.5 s until the host answers `Welcome` with the network ID of its player. Now the host knows the UDP address of that player, in its `ClientProxy`.
- **Virtual connection over UDP.** In the game each client sends `Ping` every second and the host answers `Pong`, so the client knows its ping. 5 seconds without UDP packets and the player is gone, on both sides, even if the TCP connection is still open.

### Passive replication

The host simulates the world and the clients copy the result. Nothing in the world is simulated twice.

- **Why passive.** Unity physics and `Random` give different results on different PCs, and with active replication (lockstep) one missed input splits the two games forever. With passive replication a wrong object is fixed by the next packet, 50 ms later. Our world is small (up to 8 players, a few bullets, pickups and one game state), so the bandwidth of sending the state is no problem.
- **The host is the authority** for everything two players must agree on: which objects exist, health, hits, points, rounds and the winner.
- **One exception, your own player.** Each client moves its own player at once and sends its **state** (position and rotation) to the host, as in Deliverable 3, so it never waits for a round trip to see itself move. The client does not apply the host's copy of its own position (Lab 7), only its health and respawns. The host checks every state before it replicates that player to everybody:
  - it is for the object the host gave that client in `Welcome`,
  - it is newer than the last one (sequence number),
  - it is from the current life (respawn count),
  - the move is possible: inside the arena, at most twice the normal speed and no higher than a jump.
- **Shots are requests.** A client sends `Shoot` and the host decides (cooldown, round over). If the shot is valid, the host creates the bullet, moves it, checks the hits and destroys it, and the bullet reaches every client through replication.

### Replication manager

`ReplicationManagerServer` (host) and `ReplicationManagerClient` (clients), in `Assets/XJO/Scripts/Network`.

- **Marking.** The game calls `MarkCreate` when it spawns an object, `MarkDestroy` when it removes one, and `MarkUpdate` for the rest. There is one entry per network ID, and a Create or a Destroy wins over an Update.
- **The tick.** 20 times a second the host marks every networked object for Update and `WritePackets` writes the pending entries. The same bytes go to every welcomed client. Each packet stays under 1200 bytes: if the entries do not fit, another packet starts with its own header and sequence number.
- **Every object writes and reads itself.** The manager only knows `NetObject`: its network ID, its type and its `Write` and `Read`. The type byte (`NetObjectType`) says which prefab the client instantiates.
- **The client.** `ReadPacket` drops a packet that is not newer than the last one it kept. For each entry it finds the object by network ID: Destroy removes it, Create and Update find the object (or create it if it does not exist yet) and let it read its fields.
- **Network IDs.** Only the host creates them, in its `LinkingContext` (1, 2, 3..., never reused). The clients register each object with the ID that comes in the packet.
- **Joining.** When a client's `Hello` arrives, the host marks a Create for every networked object, so the new client gets the whole world.

```
[MsgType.Replication 1 byte][sequence 4][count 4]          header, 9 bytes
  [network ID 4][action 1]                                 Destroy: 5 bytes
  [network ID 4][action 1][type 1][the object's fields]    Create and Update
```

| Object | Type | Fields | Bytes per entry |
| --- | --- | --- | --- |
| `NetPlayer` | 0 | player id, position, rotation, **health**, respawns | 6 + 28 |
| `NetBullet` | 1 | position, direction, who shot it | 6 + 24 |
| `NetGameState` | 2 | round, winner, the last kill (counter, killer, victim), **points** of each player | 6 + 24 + 4 per player |
| `NetPickup` | 3 | position | 6 + 12 |

That is three kinds of data in the same packet: positions (players, bullets and pickups), health and respawns, and the state of the match. **Bullets and pickups are created and destroyed while you play.** A packet with 4 players, the game state, 10 bullets and 2 pickups is 527 bytes.

## Extras

- **Health, hit flash and kill message.** Each player has 3 health and a health bar over its name, and flashes white when it is hit. A kill shows "Anna got Bob" at the top. Every screen works these out from the replicated state (health and the kill counter of the game state), so nothing extra travels and they look the same everywhere.
- **Health pickups.** Every 6 seconds the host creates a pickup on a free point of `PickupPoints`, away from the players (at most 2 at once). The host checks who walks over it, gives the health and destroys it.
- **More than 2 players:** up to 8, one per spawn point. Each player has its own color, spawn point and name over its head.
- **Debug overlay (F1),** the one given in Lab 6: packets and bytes per second in each direction, number of networked objects, one line per client on the host (object, address, ping, time since its last packet), and the network ID over every player and bullet. It has sliders for the network simulator and a Disconnect / End game button.
- **Network simulator.** `NetSim` is inside `UdpChannel`, so every UDP packet goes through it, on the host and on the clients. The sliders add latency, jitter and packet loss to what that PC sends. At 0, the default, packets leave at once.
- **Leaving and lost players:** a player that leaves, or stops sending for 5 seconds, is destroyed through replication. If the host leaves or disappears, the clients go back to the menu.

### How we keep the lag low

- **Your player moves at once.** Each PC moves its own player without asking the host, and then sends the new state.
- **Small messages.** A player entry is 34 bytes and a bullet 30, in binary.
- **20 packets a second.** It is enough because remote players move smoothly towards each new position (a jump bigger than 4 units, a respawn, teleports them), and bullets fly in a straight line, so every PC moves them between two packets and only corrects them if they are more than 1 unit away.
- **UDP does not wait for lost packets.** If a packet is lost, a newer one arrives 50 ms later.

### How we make sure the important messages arrive

| What happens | What we do |
| --- | --- |
| An Update is lost | The next tick sends a newer one |
| A Create is lost | Creates are repeated for 1 s, and every Update carries the type, so the next Update creates the object |
| A Destroy is lost | Destroys are repeated for 1 s, so no ghost stays |
| An old packet arrives after a newer one | The sequence number drops it, so nothing jumps back |
| A client's old state arrives after a newer one | `TransformDTO` has a sequence number too, and the host drops it |
| A client's state from before its respawn arrives | `TransformDTO` carries the respawn count, and the host drops it |
| A shot request is lost | It is sent 3 times, 50 ms apart, with a shot id, and the host keeps only the first copy |
| A hit or a kill | They are not separate events: health, points, the kill counter and the respawn count are part of the state, so the next packet always has them |

### Tests with a bad network

We tested a real host (the exe) with two clients and the simulator on both sides. Each position goes client A -> host -> client B, so it crosses the bad network twice.

| On each side | Delay A -> B | Times A went back on B's screen | Bullets seen by B | Ghost bullets left |
| --- | --- | --- | --- | --- |
| Perfect network | 17 ms | 0 | 12 of 12 | 0 |
| 200 ms latency | 420 ms | 0 | 12 of 12 | 0 |
| 100 ms latency, 50 ms jitter | 212 ms | 0 | 12 of 12 | 0 |
| 10 % loss | 23 ms | 0 | 12 of 12 | 0 |
| 30 % loss (4 runs) | 28-43 ms | 0 | 46 of 48 | 0 |

With the Deliverable 3 version, 100 ms latency and 50 ms jitter made 21 % of the positions arrive after a newer one (the player jumped back), and 30 % loss lost 6 of 13 shots. We also have automated tests of the lobby, the UDP handshake and the replication, and ran a real host with two real client exes at the same time, with no errors in any log.

## Known bugs

- **A shot is lost if its 3 copies are.** Then nobody sees that bullet, not even the shooter, and it does not count. With 10 % loss that is 1 shot in 1000.
- **The movement check is simple.** A modified client cannot teleport, fly or leave the arena, but it could still move up to twice the normal speed.

## Limitations

Not bugs, but things the game does not do yet. The first two are the work of the next deliverable (latency and jitter).

- **Your own bullets appear late.** A shot is a request to the host, so your bullet appears after a round trip (with 200 ms each way, 400 ms later). There is no client prediction yet.
- **Hits are decided with the host's view.** On the host, each client's player is where its last state said, one trip late. With latency, a shot that looks like a hit on a client's screen can miss, and the other way round. There is no lag compensation yet.
- **The full world every tick.** Every object is sent 20 times a second, even if it did not change. It is fine for this game, but it grows with the number of objects.
- **No joining a game that has started.** The lobby refuses it, even though the replication would send the new player the whole world.

## What changed since Deliverable 3

- **The feedback: TCP for the chat and UDP for the game, together.** Deliverable 3 had a separate TCP lobby and a UDP lobby. Now there is one lobby: the lobby and the chat go over TCP and the game over UDP, with a Hello / Welcome handshake and a virtual connection (ping and timeouts).
- **World state replication.** The host no longer relays each `Transform` and `Shoot`. It sends the whole world 20 times a second with the replication manager, and the `Score` message is now the replicated `NetGameState`.
- **Repeated names** are refused with a `REFUSE` message, also if it is the host's name.
- **A second host on the same PC** shows "Could not open port 9050" in the room instead of failing silently.
- **A lost host in the lobby** is noticed at once, because the TCP connection breaks. Joining an IP where nobody is hosting says so instead of waiting.
- **A lost shot was lost for good, or seen by the shooter only.** Now each request is sent 3 times, only the host creates bullets, and every client sees each bullet the host created.
- **A bullet could still score after the round was won.** Hits now count only while nobody has won, and shots are refused after the win.
- **Players jumped back with jitter.** Fixed with sequence numbers.
- **Hits used the smoothed position** the host draws, which is behind the real one. Now they use the last state each client sent.
- **Movement was not checked by the host.** Now a client cannot leave the arena, move faster than twice the normal speed or fly.
- **No player limit, and colors repeated after 6 players.** The room now takes at most 8 players and refuses the next one, and there are 8 colors, one per player.
- New files: `TcpLink`, `TcpAcceptor`, `UdpChannel`, `ClientProxy`, `LinkingContext`, `NetObject`, `ReplicationManagerServer`, `ReplicationManagerClient`, `NetSim`, `NetDebugOverlay`, `NetPlayer`, `NetBullet`, `NetGameState`, `NetPickup` and `HealthBar`, plus the `Pickup`, `GameState` and `HealthBar` prefabs. `NetworkGame` is split in `NetworkGame`, `NetworkGameHost` and `NetworkGameHud`.
- Spawn points, pickup points, name labels and health bars are objects of the `S_Game` scene, not built in code.
- The project moved to `Assets/XJO`, with the scripts split in `Network`, `Lobby` and `Game`.

## Who did what

| Member | Work |
| --- | --- |
| **Víctor Cárdenas Hormigo** | Project organization (`Assets/XJO`, scripts split by topic). World state replication: `NetObject`, the linking context, `ReplicationManagerServer` and `ReplicationManagerClient` (marking, the tick, packets under 1200 bytes, repeated Creates and Destroys, sequence numbers). The host and client structure of `NetworkGame`, `NetPlayer` and `NetGameState`. README and build. |
| **Pau González** | TCP for the lobby and the chat and UDP for the game (the feedback of Deliverable 3). `TcpLink`, `TcpAcceptor`, `UdpChannel` and `ClientProxy`. The Hello / Welcome handshake, ping, pong and timeouts. Refused names, full rooms and the port-in-use error. Command line options. |
| **Marc Amo Mateu** | The state of your own player with its sequence number and respawns, and the host's checks (old states, states from before a respawn, speed, height and arena). Shots as requests sent 3 times, and the bullets created, moved and destroyed by the host (`NetBullet`). Hits, health, points and rounds. |
| **Noa Pont** | The network simulator and the debug overlay (Lab 6), and the tests with a bad network. Health bars, the hit flash and the kill message. Health pickups (`NetPickup`), and the spawn points, pickup points, name labels and health bars in the scene. |
