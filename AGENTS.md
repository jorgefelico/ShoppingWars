# Repository Guidelines

## Project Overview

**Shopping Wars** is a fast-paced first-person multiplayer combat game built with **Godot 4.7** and **C#** (Godot.NET.Sdk 4.7.2, .NET 8). Up to 4 players run around an enclosed supermarket arena during a **Shopping phase**, buy products using cash, and fight in a **Battle Royale phase** using thrown and swung store products as weapons while dodging dynamic ambient store events, surviving the shrinking **Arena Safe Zone**, avoiding security camera lasers, dodging the **Groomba** store-vacuum hazard, competing for **Manager's Special** supply drops, and enduring the sarcastic PA commentary of store manager **Mr. Henderson**.

- **Engine:** Godot 4.7 Mono/.NET build, Forward Plus renderer, **Jolt Physics** (`project.godot`).
- **Visual Style & Graphics Pipeline (Style B: High-End Stylized PBR):** High-End Stylized PBR aesthetic (*Overcooked: All You Can Eat*, *Fall Guys*, *Grounded*) featuring tactile dielectric materials, clearcoat retail floor wax sheen, clean beveled chamfered architecture, rich department banners, double-sided 3D signage, pop-in floating damage text, 2D comic HUD hover cards (`ItemHoverBox.cs`), rigged 3D stickman player character models with blend-space animations (`Prefabs/PlayerModel.tscn`), commercial glass reach-in refrigerators (`Prefabs/Refrigrator.tscn`), spring-damped double-swing warehouse backroom doors (`WarehouseDoors.cs`), and a 3D diorama Main Menu scene with baked LightmapGI (`Scenes/MainMenu.tscn`).
- **High-Fidelity Rendering Pipeline:** Scalable graphics presets (`Low`, `Medium`, `High`, `Ultra`) featuring Temporal Anti-Aliasing (TAA) combined with SMAA, full-resolution Screen-Space Reflections (SSR) with calibrated 48–96 step depth tolerance, 16x Anisotropic Filtering across all textures, calibrated 12-probe department and aisle-aligned ReflectionProbes with eye-level origin offsets (`Y = 2.3m`) and 4m blend bands, 4K to 8K soft PCF shadow atlases (`SoftUltra` PCF-64) with 32-bit float depth precision, cubemap omni projection (`omni_shadow_mode = 1`), physical bulb sizes (`light_size = 0.35`), full-resolution Screen-Space Ambient Occlusion (SSAO) with 1.5m radius and 2.0 intensity, Screen-Space Indirect Lighting (SSIL) with 1.25 intensity for colored indirect bounce, photographic Screen bloom with HDR luminance clamping, ACES filmic tonemapping (`tonemap_white = 4.0`), clean atmospheric aisle god-rays via volumetric fog (`0.0004`–`0.0007` density with black emission), GPU turbulence dust motes and sprinkler mist particles (`AmbientAtmosphere.cs`), dielectric polished commercial supermarket terrazzo tiles (`supermarket_terrazzo_tiles_*_2k.jpg`, CC0) with diffuse, normal, roughness, and high-gloss commercial floor wax clearcoat, beveled architectural columns and checkout counters, department accent spotlights, continuous extruded price tag shelf rails, retro banded walls (`banded_wall.gdshader`), floor queue safety markings, and glowing POS displays (`tv_screen_lit.tres`).
- **Main scene:** `Scenes/MainMenu.tscn` (`uid://jb0i3ii5gkwf`) — Features a live 3D supermarket diorama background with baked LightmapGI, animated Groomba, Potato Gun display, banded wall aesthetic, comic arcade UI, and theme soundtrack (`Prime_Time_Jackpot.mp3`).
- **Primary arena gameplay scene:** `Scenes/StoreInterior.tscn` (`uid://b3t8q7m1n5x2`).
- **Prototype/test arena scene:** `Scenes/world.tscn` (`uid://l188u5sqw25o`).
- **Physics layers:** 1 = `World`, 2 = `Player` (`[layer_names]`).

---

## Game Design & Core Loop (Implemented)

Shopping Wars is designed as a **4-player** store battle royale with **Steam P2P Relay multiplayer**, native **Solo Practice Mode** (offline single-player exploration, combat training against autonomous **AI Shopper Bots** ["Bot Bob" & "Bot Karen"], hazard survival, and weapon testing), and **Local LAN Multiplayer** (`ENetMultiplayerPeer` on port 7000 for offline play and dual-instance testing).

### Game Loop — Match Phases & Transitions (`GameManager.cs`)

1. **Lobby phase (`Lobby`)** — Initial spawn and waiting lobby state before match start. Players can move around the store freely, choose their **Player Perk** (`[P]`), review controls (`[H]`), or adjust match settings (`[Esc]`). The host or server player interacts with the `ReadyUp` button (`E`) to kick off the match. Mr. Henderson welcomes shoppers over the store PA.
2. **Shopping Transition (`ShoppingTransition`)** — 5-second pre-shopping warmup countdown (`PREPARE TO SHOP!`). Allows players to scout aisles and sprint into position before store shelves open. Purchasing is disabled.
3. **Shopping phase (`Shopping`)** — Timed purchasing spree (default 50s). Players start with **$175** and buy items off store shelves, coolers, and display tables (`E`). Purchasing deducts `Product.Price` (affected by discounts). Thrown items and melee strikes deal **no damage** during this phase. Halfway through the timer, Mr. Henderson chimes in to hurry shoppers along.
4. **Battle Transition (`BattleTransition`)** — 10-second store lockdown countdown (`STORE LOCKDOWN - PREPARE FOR BATTLE!`). Purchasing is disabled, player perks lock in, and unbought shelf items lock down (unless using the *Scavenger* perk). Gives players time to select weapon slots and take cover before combat begins.
5. **Battle Royale phase (`BattleRoyale`)** — When the battle transition timer expires, combat activates with a warning alarm (`GamePhaseHUD` displays a red warning banner). Store items deal damage when thrown (`LMB`) or used in melee swings (`RMB`). The **Arena Safe Zone** ring begins shrinking, the **Groomba** hazard activates, **Laser Cameras** target trespassers, **Manager's Special Drops** parachute in, and server-authoritative **Ambient Events** trigger dynamically. Consumable items can be eaten (`[R]`) to restore health.
6. **Game Over / Winner phase (`GameOver`)** — Triggered when only one player remains alive (last shopper standing), if all players are eliminated (draw), or when the battle timer expires (highest remaining HP winner or tiebreaker draw).
   - Broadcasts `RpcSyncGameOver` to all clients with `winnerName`, `isDraw`, and computed match awards.
   - Displays an animated Victory Royale / Defeat / Draw end screen (`GamePhaseHUD.tscn`) with champion details and **End-of-Match MVP Accolades & Comic Superlatives** (*Bargain Hunter MVP*, *Home Run Champion*, *Janitor of the Match*, *Long-Bomb Sniper*).
   - Mr. Henderson delivers victory or draw commentary over the PA.
   - Unlocks the mouse cursor.
   - Host can click **"Restart Match"** (`RestartMatch()` / `RestartGame()`), broadcasting `RpcClientRestartMatch`, resetting caches, and reloading `Scenes/StoreInterior.tscn` for all connected players.
   - Any player can click **"Main Menu"** (`ReturnToMainMenu()`) to leave the Steam lobby, close active multiplayer peers, clear rich presence, unlock the cursor, and return cleanly to `Scenes/MainMenu.tscn`.

---

### Key Gameplay Systems

**Store Announcer & Personality — Mr. Henderson (`ManagerAnnouncer.cs`, `ManagerEmotion.cs`):**
- Chronically overworked, passive-aggressive General Manager of SuperMart Store #404.
- Broadcasts announcements arena-wide through spatial ceiling speakers (`CeilingSpeaker.cs`) or 2D fallback with store chime (`Sounds/store_chime.wav`), voice ducking, and a dedicated procedural **`Intercom` Audio Bus** (`SettingsManager.cs`) configured with high-pass, low-pass, and realistic commercial acoustics reverb for authentic in-store PA broadcasts.
- **Priority Queue System (P1–P4):** Critical announcements (Phase changes, Game Over) interrupt lower-priority announcements; kills, weapon roasts, and flavor commentary queue cleanly with debounce and stale-line dropping.
- **Dynamic Dialogue Reactions:**
  - *Phase Announcements:* Lobby welcome, shopping start, 25-second warning, lockdown sirens, battle start, and match end.
  - *First Blood & Multikills:* "BOGO Special: Buy One, Get One FREE COFFIN!" (Double Kill), "TRIPLE KILL!" (Triple Kill).
  - *Weapon-Specific Roasts:* Tailored lines when players are eliminated with watermelons, stale baguettes, sledgehammers/tools, cookware, propane tanks, hot dogs, TVs, and more.
  - *Store Events & Hazards:* Custom quips for safe zone contraction, supply drops, bounties, and all 8 ambient events.
- **Intercom HUD Overlay (`GamePhaseHUD.cs`):** Slides down from the top of the screen with a live broadcast LED dot, channel title, dialogue text, and 7 reactive ASCII cartoon portraits matching `ManagerEmotion` (`Neutral ( ಠ_ಠ )`, `Annoyed ( ¬_¬ )`, `Greedy ( $ ‿ $ )`, `Panicked ( ⊙_⊙; )`, `Enraged ( >皿< )`, `Megaphone 📢( ᐛ )`, `Smug ( ˘‿˘ )`). Debug testable via `[F2]`. Features calibrated banner typography scaling to ensure clean sightlines and preserve player peripheral vision during active combat.

**Player Character Model & Animations (`Prefabs/PlayerModel.tscn`, `Animations/`):**
- Replaced placeholder capsule meshes with a rigged 3D stickman character model.
- Controlled via `AnimationTree` with `AnimationNodeBlendSpace1D` smoothly interpolating between linear looping `idle`, `walk`, and `run` animations based on movement velocity and sprint state.
- Automatically aligned with player head pitch and camera orientation, hidden locally for the active player camera and visible for remote clones and spectators.

**Player Perks System (`PlayerPerk.cs`):**
- Shoppers customize their playstyle during the Lobby phase via the perk selection modal (`[P]`) or HUD cards:
  - **Bargain Hunter (💰)** — 25% discount on all store purchases.
  - **Power Arm (💪)** — +30% throw velocity, +25% bonus throw damage, and +25% bonus melee damage.
  - **Tank (🛡️)** — Increases starting and maximum HP to 260 (base is 200 HP).
  - **Scavenger (🎒)** — Bypasses store lockdown, allowing players to raid locked shelves during the Battle Royale phase for free.
  - **Speed Demon (⚡)** — Grants +20% constant movement speed.
  - **Sticky Fingers (🧤)** — Unlocks an extra 6th inventory slot (`slot6`, key `6`).

**Health, Damage Grace & Kill Rewards (`Health.cs`, `PlayerController.cs`):**
- Base player health is **200 HP** (Tank perk: **260 HP**).
- **Damage Grace Window (`DamageGraceDuration = 0.22s`):** Dampens rapid consecutive hits within 0.22s by 50% to prevent instant multi-projectile deletion (shotgun effect) while keeping combat punchy.
- **Kill Rewards:** Eliminating an opponent awards the killer **+35 HP heal**, **+$50 cash**, and a **4-second speed boost**.

**Store Bounty System — "Customer of the Month" (`GameManager.cs`, `PlayerController.cs`):**
- Server-authoritative anti-snowball / comeback mechanic during the Battle Royale phase.
- When a dominant player reaches 2+ kills, a **$50 Bounty** is placed on their head.
- Broadcasts an arena announcement via Mr. Henderson, shows a HUD notification, and attaches a 3D target billboard (`🎯 $50 BOUNTY 🎯`) above the bounty player.
- Slaying the bounty target awards **+$75 bonus cash** to the killer and triggers celebratory PA commentary.

**Manager's Special Airdrop (`ManagersSpecialDrop.cs`, `GameManager.cs`):**
- Dynamic mid-combat contested supply drop spawned in the arena during the Battle Royale phase.
- Features a glowing golden crate, rotating star pivot, high-intensity ceiling spotlight beam, beacon light, and ambient chime.
- Announced over the PA by Mr. Henderson ("Manager's Special on aisle clearance!").
- Shoppers can claim the drop via `[E]` or smash it open with damage (`IDamageable`).
- Bursts with golden spark FX and dispenses 3–4 high-tier rare weapons (Sledgehammer, Propane Tank, Frying Pan, Pill Bottle, Watermelon, FlatScreen TV, Fire Extinguisher) plus cash bonuses.

**Item Hover Cards (`ItemHoverBox.cs`):**
- 2D center-screen comic-styled HUD card positioned just below the crosshair.
- Dynamically displays item icon, title, price badge (highlighting Bargain Hunter discounts), and rich stats:
  - Damage & Melee Durability (e.g. `💥 30 DMG`, `🔨 4 HITS`)
  - Healing amount for consumables (`💚 +25 HP`)
  - Special attributes (e.g. `⚡ EXPLOSIVE AOE`, `🫧 BUBBLY FOAM`, `🥤 FIZZY SPRAY`)
  - Interaction key prompt (`[E] Buy`, `[E] Take`, `[E] Claim Special`, `[E] Ready Up`)
- Smoothly fades in and out with tweening, replacing cluttered 3D floating world labels.

**Onboarding & Controls Guide (`OnboardingContent.cs`, `MainMenu.cs`, `GamePhaseHUD.cs`):**
- Unified rules and controls reference shared between the Main Menu and in-game HUD.
- **Pre-Match Onboarding Popup:** Appears automatically in the Main Menu when clicking Host, Join, or accepting an invite so players can review rules & controls comfortably before the level loads.
- **In-Game Guide Modal:** Instantly toggled with `[H]` during gameplay.

**End-of-Match MVP Accolades & Comic Superlatives (`GameManager.cs`, `GamePhaseHUD.cs`):**
- Server-authoritative match performance tracking (`TotalCashSpent`, `HomeRunsHit`, `HazardsKilled`, `LongestKillDistance`).
- Synchronized via `RpcSyncGameOver` and celebrated on the Game Over screen with comic accolade cards:
  - 💰 **Bargain Hunter MVP:** Highest spender on store purchases and clearance.
  - ⚾ **Home Run Champion:** Most incoming airborne projectiles batted back and deflected.
  - 🧹 **Janitor of the Match:** Most Groombas and rogue supermarket hazards destroyed.
  - 🎯 **Long-Bomb Sniper:** Longest projectile elimination distance across the supermarket.

**Combat, Melee & Consumables:**
- **Throwing & Charged Fastballs (`LMB` / `fire`)**: 
  - *Quick Throw*: Tap `LMB` (<0.12s) to throw held item with standard physics velocity and base damage.
  - *Charged Fastball Throw*: Hold `LMB` (0.12s–0.55s) to charge up a blazing fastball! Delivers up to **+50% projectile velocity**, **+35% bonus kinetic damage**, smooth pitcher windup hand pullback animation, energetic bracket tremor, and reticle charge arc indicator on `ComicCrosshair` that flashes gold/crimson when primed (`FASTBALL!`).
- **Mid-Air Batting & Parrying (`RMB` / `alt_fire`)**:
  - Timing a melee strike with held weapons against incoming airborne projectiles bats and deflects them back along player aim at **1.35x–1.65x speed** with bonus kinetic damage!
  - *Baseball Bat*: Knocks home runs (`⚾ HOME RUN!`, 1.6x speed, wooden bat crack SFX, and chance of Mr. Henderson stadium commentary).
  - *Metal Cookware & Tools* (Frying Pan, Sledgehammer, Pipe Wrench, Crowbar): Clangs projectiles back (`💥 CLANG! DEFLECTED!`, 1.5x speed, metallic clang SFX).
  - *Bare Fists*: Parries projectiles (`💥 PARRY!`, 1.35x speed, punch thud SFX).
  - Transfers thrower ownership to the batter with multiplayer synchronization (`RpcBatProjectile`), authoritatively crediting hits and eliminations to the deflector.
- **Comic Speed Trails & Wind Whooshes (`Product.cs`, `PlayerAudio.cs`)**:
  - High-speed and fastball throws leave category-specific world-space particle trails (`CpuParticles3D`, `LocalCoords = false`):
    - *Soda*: Fizzy carbonated cola bubbles.
    - *Electronics*: Electric cyan/blue zap sparks.
    - *Soaps & Detergents*: Bubbly soapy foam suds.
    - *Produce & Fruit*: Juicy fruit droplets matching the fruit's interior color.
    - *Fastballs & Heavy Items*: Slicing comic wind streaks, golden speed lines, dynamic point light illumination, and procedural whipping fastball whoosh SFX.
    - Particles smoothly dissipate on impact without abrupt vanishing.
- **Melee Strikes (`RMB` / `alt_fire`)**: Raycast melee attack with camera trauma and hit animation.
  - Bare fists deal 12 damage.
  - Held items act as blunt melee weapons dealing 60% of item damage (min 15 dmg) with item durability (`MeleeDurability`, default 4 hits) before shattering.
- **Procedural Viewmodel Sway & Locomotion Bobbing (`PlayerController.cs`)**:
  - *Mouse Look Sway*: Held items lag subtly behind rapid camera yaw and pitch with damped spring physics, keeping weapons feeling weighty and physical.
  - *Locomotion Bobbing*: Stride-synchronized vertical and horizontal sinusoidal bobbing during walking and sprinting, complete with subtle wrist rolls.
  - *Jump & Landing Compression*: Dynamic downward dip upon landing from jumps that springs smoothly back into rest position.
  - *Resting Idle Breathing*: Delicate rhythmic breathing cycle keeping held items alive when standing still.
  - Seamlessly blends out and yields priority during fastball wind-ups and melee strikes.
- **Terrazzo Wax Powerslides & Floor Slips (`PlayerController.cs`, `BananaPeel.cs`, `PlayerAudio.cs`)**:
  - *Powerslide*: Pressing `Crouch` (`Ctrl` / `C`) while sprinting initiates a smooth, momentum-damped powerslide across polished retail floor wax. Lowers player collision height and camera pitch (evading laser beams and airborne projectiles), delivers a camera FOV boost, and triggers realistic sneaker rubber skid friction SFX.
  - *Floor Slips & Banana Traps*: Running across slick surfaces (e.g. fire sprinkler water) or stepping on a deployed `BananaPeel` triggers an involuntary skid, a 360-degree flail spin, squeaking rubber audio, a comic floating `WHOA!` indicator, and temporary steering loss.
- **Tactical Product Identity & Utility**:
  - *Propane Tank*: High-yield explosive. Detonates upon projectile impact dealing 65 AOE damage, launching radial physics shockwaves that blow props across aisles and knock down nearby shoppers.
  - *Fire Extinguisher*: Pressurized chemical extinguisher. Releases a dense, expanding CO2 smoke screen that blinds `LaserCamera` security sensors and obscures sightlines for tactical retreats.
  - *Banana Peel (`BananaPeel.cs`)*: Generated when throwing or consuming bananas. Deploys a physical floor trap that sends sprinting opponents into a comic slip-and-slide.
  - *Boombox (`BoomboxLure.cs`)*: Deploys a grooving retail party track acting as an acoustic decoy, drawing Groomba and Cartsferatu aggro away from combatants.
- **Consumables (`[R]`)**: Products with `IsConsumable` (such as `PillBottle` and `SodaCan`) heal the player when consumed, removing the item from inventory with sound and camera feedback.
- **Dynamic Physics Body Pushing (`PlayerController.cs`)**: Walking into loose dynamic physics props and dropped floor products (`RigidBody3D`, `!Freeze`) detects kinematic slide collisions and applies direct horizontal impulses scaled to movement velocity (`pushForce = Clamp(Velocity.Length() * 2.0, 2.0, 15.0)`), allowing players to kick or shove store items and clutter around the aisles naturally without catching or snagging.
- **Interactive Store Environment & Props (`PushableCart.cs`, `CashRegister.cs`)**:
  - *Pushable Shopping Carts (`PushableCart.cs`, `Prefabs/PushableCart.tscn`)*: Interactive carts stationed at entrances and cart corrals. Players can grab carts (`[E]`) to push them with a +25% sprint speed boost, realistic squeaky caster wheel audio, and 25 ramming contact damage with crash clangs. Pressing `[E]` or `[Space]` shoves the cart forward as a high-momentum battering ram down supermarket aisles.
  - *Smashable Cash Registers (`CashRegister.cs`)*: Destructible checkout registers mounted on POS counters. Dealing weapon damage pops the cash drawer open with a mechanical `CHING!` bell, dispensing +$30 instant cash loot and paper currency confetti.
- **Solo Practice AI Shopper Bots (`ShopperBot.cs`)**:
  - Offline practice mode spawns autonomous AI shopper bots ("Bot Bob" & "Bot Karen") powered by `NavigationAgent3D` with dynamic obstacle avoidance and repathing.
  - *Shopping Phase*: Scours aisles, coolers, and display tables to hoard shelf items into their inventories.
  - *Battle Royale Phase*: Engages players with ranged product throws, charged fastballs, melee retaliation when cornered, and strategic retreats toward consumable food/drinks when damaged.

**Combat Feedback & Visual FX:**
- **Hit Marker (`HitMarker.cs`)**: Screen-centered crosshair flash on damage dealt with procedural audio ticks (higher pitch tick on hit, lower bass thump on elimination).
- **Floating Damage Numbers (`FloatingDamageNumber.cs`)**: Animated 3D popups above hit targets featuring randomized tilt, comic punch scaling, and color-coded tiers:
  - *Light (< 20 dmg)*: Lemon yellow text (`-15`).
  - *Medium (20–39 dmg)*: Neon orange text with comic suffix (`-25 POW!`).
  - *Heavy (40+ dmg)*: Crimson text (`-50 CRIT!`).
  - *Elimination*: Red bold text (`K.O.!`).
- **Damage Overlay (`DamageOverlay.cs`)**: Red screen vignette flash on taking damage along with directional edge indicators pointing towards the incoming damage vector.
- **Specialized Splatters (`SpecialSplatters.cs`, `WatermelonSplatter.cs`, `FruitSplatter.cs`)**:
  - *Soaps & Detergents*: Cyan/white bubbly foam burst.
  - *Soda Cans*: Fizzy carbonated cola spray.
  - *Bakery & Snacks*: Pastry crumbs, cereal flakes, and debris.
  - *Electronics*: Blue electrical spark discharge and crackles.
  - *Produce*: Juicy fruit mist, splatter droplets, pulp chunks, and seeds.

**Audio Systems (`PlayerAudio.cs`, `CeilingSpeaker.cs`, `SettingsManager.cs`):**
- **Spatial Player Audio (`PlayerAudio.cs`)**: 3D footsteps (walk/sprint alternating left and right feet, heard by local and remote players with distance falloff), jump sounds, landing impacts scaled by vertical velocity, throw whooshes, pickup chimes, and inventory slot switch sounds.
- **In-Store Ceiling Speakers (`CeilingSpeaker.cs`)**: Arena-wide 3D audio speakers broadcasting store background music, match phase announcements, and Mr. Henderson commentary.
- **Audio Buses & Graphics Settings Engine (`SettingsManager.cs`):**
  - *Audio Bus Architecture:* Four managed audio buses (`Master`, `Music`, `SFX`, and dynamically instantiated `Intercom` with high-pass, low-pass, and store acoustic reverb effects for authentic PA broadcasts) configured with persistent user volume sliders.
  - *Scalable Graphics Pipeline:* Presets (`Low`, `Medium`, `High`, `Ultra`) orchestrating MSAA/TAA antialiasing, positional & directional soft shadow filtering (`SoftLow` to `SoftUltra`), SSR ray steps, SSAO intensity/radius, SSIL indirect bounce, volumetric fog density/color, and GPU particle quality (`ParticlesQuality`), saved with mouse sensitivity, FOV, and window display modes to `user://settings.cfg`.

**Hazards & Arena Dynamics:**
- **Shrinking Arena Safe Zone (`ArenaZoneManager.cs`)**: Server-authoritative Battle Royale safe zone ring that contracts in stages to unpredictable, randomized supermarket departments and aisles (nested circle progression: 116m whole store $\to$ 58m $\to$ 28m $\to$ 12m final showdown on playable floor). Renders an animated glowing floor-to-ceiling energy barrier, broadcasts department-aware HUD status and directional alerts, synchronizes positions and radii to multiplayer clients, directs Manager's Special drops into active zones, and ticks 6 DPS to players caught outside.
- **Security Camera Lasers (`LaserCamera.cs`)**:
  - Sweeping wall/ceiling cameras with scanning yaw/pitch, spotlight vision cones, player target tracking, and continuous damage ticks during the Battle phase.
  - **Procedural 3D Audio Synthesis**: Generates realtime 16-bit PCM WAV audio for spatial feedback:
    - *Lock-On Warning Chirp*: High-tech digital dual-tone chirp (`PIP-PIP!`, 1950Hz $\to$ 2650Hz) upon acquiring and tracking a player target (`_lockOnAudioPlayer`).
    - *Continuous Laser Beam Hum*: 120Hz power hum with 880Hz carrier frequency and 8Hz wobble modulation playing continuously while actively firing (`_beamAudioPlayer`).
    - *High-Voltage Zap Discharge*: Sharp 3400Hz $\to$ 350Hz electrical burn zap sweep with sub-bass punch played on damage tick and synchronized across network clients (`RpcPlayLaserZap`).
  - **Smoke Blinding & Counterplay**: Discharged Fire Extinguisher CO2 smoke screens blind the camera's optical sensor, temporarily breaking tracking and disabling laser firing.
- **Groomba Robot Vacuum (`Groomba.cs`, inherits `PatrolEnemy.cs`):**
  - Pathfinds using `NavigationAgent3D` (Edge-centered corridor pathing, 0.45m waypoint threshold, 3m repath radius) and floor-filtered navmesh targets.
  - Features dynamic **Stuck Detection & Corner Recovery**: detects obstacle entrapment (>0.55s stuck), triggers an active reverse/deflection maneuver with an alarmed expression (`O _ O`), and repaths automatically.
  - Active wall/corner sliding deflection (`KinematicCollision3D` normal projection) and smooth yaw turning prevent grinding or pinning on gondola shelf corners.
  - Calibrated 0.38m cylinder collision radius provides a 12cm clearance cushion inside the 0.5m NavMesh margin.
  - **Sentient Perception & Senses**:
    - *Aisle Vision*: Forward vision cone with physics raycast line-of-sight up to 18m (22m in Search/alerted mode).
    - *360° Ultrasonic Proximity*: Detects players sneaking within 5m in any direction.
    - *Acoustic Sprint Sensing*: Hears sprinting footsteps within 12m; engages if in view or investigates corners if obstructed.
    - *Acoustic Disturbance & Litter Detection*: Hears thrown products impacting or landing within a 22m radius. If line-of-sight to the thrower is clear, Groomba identifies the culprit, becomes enraged (`> 皿 <`), and charges to attack (`"NO LITTERING!"`, `"YOU THREW THAT!"`, `"CLEANING VIOLATION!"`). If the thrower threw from behind cover, Groomba investigates the impact site at accelerated speed (4.2 m/s), inspects the mess with a judgemental face (`ಠ _ ಠ`), and performs a swivel scan.
    - *Near-Miss Evasion*: In-flight projectiles passing within 2.8m or landing within 3.5m trigger an emergency flinch/jolt (`O _ O`, `"WHOA!"`, `"DODGE!"`) and turn Groomba towards the attacker.
  - **FSM States**: `Patrol` (green ring, `^ ‿ ^` face), `Attack` (red ring, `> 皿 <` face, 28m chase with corner memory), `Search` (amber ring, `⊙ _ ⊙` / `! _ !` / `ಠ _ ಠ` face, investigates disturbances and scans last known positions).
  - **Ground Objects Suction & Dustbin Drop (`VacuumRadius = 1.4m`)**:
    - During patrol and movement, actively scans for loose products lying on the ground within a 1.4m radius.
    - Sucks up ground objects with procedural cartoon suction audio (`*SLURP!*`), nozzle intake vortex particles, and expressive digital LED reactions (`( ˶˘ ³˶ )`, `"CLEANED!"`, `"VACUUMED!"`, `"DUSTBIN +1"`), storing them inside its internal dustbin.
    - Preserves shelved and held products, selectively targeting dropped, thrown, or dislodged floor items.
    - Upon destruction (`K.O.!`), Groomba detonates and violently ejects all swallowed items from its dustbin outward in a high-velocity loot spray for shoppers to claim.
  - Deals 15 contact damage with cooldown, displays kill reaction (`˘ ‿ ˘`, `"TRASH DISPOSED!"`), and self-destructs or detonates when destroyed via thrown items (`FloatingDamageNumber` displays `K.O.!`).
- **Possessed Shopping Cart — "Cartsferatu" (`PossessedCart.cs`):**
  - Terrifying runaway supermarket shopping cart with wobbly squeaking caster wheel, piercing crimson headlights, and red undercarriage glow.
  - Physics model upgraded from a square box shape to a **0.44m radius CylinderShape3D**, eliminating sharp 90-degree box corners that snared on shelves and table corners.
  - Features dynamic **Stuck Detection & Corner Recovery**: detects entrapment during patrol, reverses away from collision normals, and picks fresh ground-level destinations. During charge, detects oblique corner impacts (>0.2s caught) to trigger wall crash recoil and dizzy stun (`CLANG!`).
  - Edge-centered `NavigationAgent3D` pathing (0.55m waypoint threshold) with ground-floor target validation prevents picking unreachable elevated shelf tops.
  - **FSM States**:
    - *Patrol*: Cruises aisles at 2.5 m/s emitting rhythmic squeaky wheel clatter.
    - *Windup*: On spotting a player down an aisle, halts for 0.75s, flares headlights, rings frantic service bell (`DING DING DING!`), and spins wheels with comic spark particles (`"RAMMING SPEED!"`).
    - *Charge*: Supersonic sprint down the aisle at **10.5 m/s**! Rams players dealing 35 damage, explosive knockback (16 m/s impulse), and **knocks a product out of their inventory** onto the floor!
    - *Stunned*: If dodged and slamming into a wall or gondola shelf, Cartsferatu crashes, plays heavy metal crunch SFX, and gets stunned for 2.2s with spinning dizzy stars (`✨ @ _ @ ✨`, `"CLANG!"`), leaving it vulnerable.
    - *Destroyed*: Can be destroyed with 150 damage (or interrupted during charge with 28+ dmg). Detonates with an explosion, drops 2 high-tier weapons and cash loot, and awards +$50 to the destroyer with custom Mr. Henderson commentary.
- **Interactive Double-Swing Warehouse Doors (`WarehouseDoors.cs`, `WarehouseDoorLeaf.cs`):**
  - Industrial spring-damped swinging double doors (`Prefabs/WarehouseDoors.tscn`) dividing the retail sales floor from backroom storage.
  - Realistic spring-damped oscillation physics (`SpringStiffness = 38.0`, `SpringDamping = 6.8`, `MaxSwingAngleDeg = 100°`, `PushOpenSpeed = 12 rad/s`) that naturally oscillate and settle back to center after being pushed.
  - Interactive pass-through push triggers (`Area3D`) that automatically toggle door leaf collision while players, Groomba, or carts push through, preventing snagging or getting stuck in doorways.
  - Implements `IDamageable`: weapon hits and melee strikes exert angular torque and velocity impulses on individual door leaves (`OnLeafDamaged`) with metallic impact clangs and hinge creaks.
- **Volumetric Atmosphere & Fire Sprinklers (`AmbientAtmosphere.cs`):**
  - Arena-wide volumetric particle atmosphere controller (`Prefabs/AmbientAtmosphere.tscn`).
  - Spawns floating airborne dust motes with GPU turbulence noise across store interior bounds.
  - Controls ceiling sprinkler droplet emitters (`CeilingSprinklers`) and floor mist (`SprinklerMist`), actively triggered and synchronized during the `SprinklerAmbientEvent`.
  - Dynamically scales particle emissions and quality with user settings (`SettingsManager.CurrentParticlesQuality`).

**Ambient Events System (`AmbientEventManager.cs`):**
Server-authoritative dynamic event scheduler triggering 8 arena-wide events during the Battle Royale phase:
1. **Lights Out (`LightsOutAmbientEvent.cs`)** — Blackout disabling fluorescent lights, activating pulsing red beacons (`EmergencyBeacon.cs`), and dropping ambient energy.
2. **Power Surge (`PowerSurgeAmbientEvent.cs`)** — Overcharges lights with blinding emission and rapid flickering bursts (`FlickeringLight.cs`).
3. **Low Gravity (`LowGravityAmbientEvent.cs`)** — Reduces player and item gravity to 30% for high-floating jumps and long throws.
4. **Speed Frenzy (`SpeedFrenzyAmbientEvent.cs`)** — Boosts player movement speed by 60% with dynamic camera FOV flare.
5. **Dense Fog (`DenseFogAmbientEvent.cs`)** — Engulfs the store in thick volumetric fog.
6. **Groomba Rage (`GroombaRageAmbientEvent.cs`)** — Enrages the Groomba vacuum, boosting its movement speed and detection.
7. **Clearance Sale (`ClearanceSaleAmbientEvent.cs`)** — "Blue Light Special" boosting all player damage dealt by +50% (1.5x multiplier).
8. **Sprinkler Malfunction (`SprinklerAmbientEvent.cs`)** — Activates ceiling fire sprinklers and floor mist via `AmbientAtmosphere`, soaking floors to reduce friction to 25% for slippery sliding physics.

**Supermarket Environment & Dressing:**
- **Department Banners & Signs (`SupermarketDressing.cs`)**: Overhead 3D signage for Produce, Deli & Bakery, Electronics, Pharmacy, Pantry & Snacks, Apparel, Home & Hardware, and Express Checkout with toon-shaded palettes and double-sided text.
- **Storefront Entrance Glazing & Sunlight Shafts (`SupermarketDressing.cs`)**: A 26-meter architectural glass curtain wall facade at the front of the store with double-glazed glass, dark aluminum mullions, transom frame rails, dual automatic sliding glass doors with motion sensors and caution decals, illuminated entrance welcome marquee (`WELCOME TO SUPERMART #404`), and an exterior warm sunlight beam with high volumetric fog energy (`3.6`) projecting dramatic morning god rays across the polished terrazzo checkout lobby.
- **Aisle Markers, Price Rails & Queue Decals (`SupermarketDressing.cs`)**: Hanging aisle numbers, promotional shelf stickers ("50% OFF", "BUY 1 GET 1", "HOT DEAL!"), extruded shelf-edge price tag rails across all tiers, and floor safety queue decals in front of checkout lanes and warehouse doors.
- **Commercial Refrigeration & Reach-In Coolers (`Prefabs/Refrigrator.tscn`, `Models/freezer.glb`)**: Freezers and perimeter refrigerated display units with cold ice-blue interior illumination (`RefrigerationGlow`), frosted glass materials, and shelf product layouts.
- **Warehouse Storage & Pallet Logistics (`Prefabs/warehouse_shelves.tscn`)**: Heavy-duty steel pallet racking (`Models/warehouseshelf.glb`, `Models/warehouseshelftall.glb`), wooden pallets (`Models/warehousepalette.glb`), and stacked corrugated cardboard cargo boxes (`Models/largebox.glb`).
- **Architectural Banded Walls, Flags & Exit Signage (`Shaders/banded_wall.gdshader`, `Shaders/WavingFlag.gdshader`, `Prefabs/ExitSign.tscn`, `Prefabs/USFlag.tscn`)**: Retro horizontal banded wall stripes shader (`Materials/banded_wall.tres`), green illuminated exit signs (`ExitSign.tscn`), and waving promotional flags (`Shaders/WavingFlag.gdshader`).
- **Procedural Stocking (`ProceduralShelfFiller.cs`)**: Batched, asynchronous stock generator supporting 35 item varieties with department clustering, category-specific limits, and runtime seed resets.
- **Stylization Caching (`StylizationHelper.cs`)**: Cached toon materials and ink outlines (`_outlineMatCache`, `_toonMatCache`) to prevent material duplication and shader overhead across hundreds of shelf items.

**Products & Weapons Arsenal (37 Items — 36 Throwables + 1 Firearm):**
- *Firearms & Launchers:* **Potato Gun** ($35, 45 direct spud damage, 6-round pneumatic magazine, 48 m/s projectile velocity, +25% Power Arm scaling, raycast convergence, pneumatic compressed gas puff FX, mashed potato splatter (`Prefabs/PotatoSplatter.tscn`), pump reload `[R]`, indestructible PVC club melee `[RMB]`, **Super-Spuds Feature:** consuming store Russet Potatoes from inventory on reload supercharges rounds to **60 damage (+15 bonus)** with custom audio, ammo notification, and Groomba near-miss detection alerts).
- *Produce & Groceries (17 items):* Apple ($3, 20 dmg), Avocado ($4, 18 dmg), Baguette ($3, 10 dmg), Banana ($2, 12 dmg; creates a deployable `BananaPeel` floor slip trap on impact or when eaten), CerealBox ($4, 15 dmg), ChipsBag ($2, 8 dmg), ChocolateCake ($6, 16 dmg), FrozenPizza ($6, 22 dmg), Glizzy ($2, 10 dmg), Lemon ($2, 10 dmg), MilkGallon ($4, 18 dmg), Onion ($2, 10 dmg), Potato / Russet Potato ($2, 18 dmg, throwable spud or consumed as ammunition for Potato Gun Super-Spuds), SodaCan ($2, 12 dmg, consumable heal), SweetPotato ($3, 14 dmg), Watermelon ($5, 30 dmg), WineBottle ($8, 25 dmg).
- *Hardware & Tools (5 items):* Crowbar ($15, 35 dmg), PipeWrench ($12, 30 dmg), PowerDrill ($18, 35 dmg), Sledgehammer ($25, 45 dmg), PropaneTank ($30, 50 dmg direct + 65 dmg concussive explosive blast with physics shockwave and radial prop destruction).
- *Household & Appliances (9 items):* AlarmClock ($8, 15 dmg), Boombox ($16, 22 dmg; acoustic party lure that draws Groomba and Cartsferatu aggro away), CookingPot ($10, 22 dmg), DetergentJug ($6, 20 dmg), FireExtinguisher ($14, 28 dmg; releases dense CO2 smoke screen blinding Laser Cameras and obscuring sightlines), FlatScreenTV ($40, 50 dmg), FryingPan ($8, 20 dmg), Toaster ($10, 22 dmg), WetFloorSign ($7, 16 dmg).
- *Pharmacy, Sporting & Toys (5 items):* BaseballBat ($14, 32 dmg), Football ($5, 15 dmg), PillBottle ($5, 5 dmg, consumable heal), RubberDuck ($1, 2 dmg), SprayPaint ($4, 12 dmg).

---

## Multiplayer & Architecture

### Networking & Steam Integration
- **Transport:** Native **GodotSteam GDExtension** (`SteamMultiplayerPeer`) providing Steam Datagram Relay (SDR) P2P networking without port forwarding or public IP exposure.
- **Matchmaking & In-Game Lobby Browser:**
  - Steam Friends-Only lobbies created via `SteamManager.cs`.
  - Main menu features dynamic in-game invite acceptance buttons (`OnInviteReceived` event).
  - **"Join A Friend" Modal:** Discovers friends' active matches by reading Steam rich presence (`setRichPresence("lobby", lobbyId)`), allowing 1-click joining directly inside the game without relying on the Steam overlay. Rich presence is cleared on match shutdown / return to menu.
- **Local Fallback:** Supports local network testing using `ENetMultiplayerPeer` (`127.0.0.1:7000`) via `JoinLocalButton`.
- **Dynamic Spawning:** `MultiplayerSpawner` replicates players instantiated by `NetworkManager.cs`. Players spawn at numbered `SpawnPoints` markers.
- **Scene Load Handshake:** Joining clients load the level scene first and send `RpcClientReady` to the host before the host spawns their player node, preventing scene transition race conditions.
- **Network Movement Interpolation:** `PlayerController.cs` and `PatrolEnemy.cs` / `Groomba.cs` synchronize target variables (`SyncPosition`, `SyncHeadRotation`, `SyncCameraRotation`, `SyncRotation`) and perform delta-time lerping on remote clones.
- **Rematch Cleanup:** Restarting a match reloads the scene synchronously across clients, clears material caches (`StylizationHelper.ClearCache()`), resets spawn counts (`ProceduralShelfFiller.ResetGlobalSpawnCounts()`), and scatters players to random spawn points.

### Autoloads
Configured in `project.godot`:
1. `SteamManager` (`Scripts/SteamManager.cs`) — Steam lifecycle, lobby management, GodotSteam integration, rich presence advertising, persona queries.
2. `NetworkManager` (`Scripts/NetworkManager.cs`) — Connection lifecycle, client readiness handshake (`RpcClientReady`), player instancing, level loading, match restart orchestration.

---

### C# Scripts Inventory (69 Files)

#### Core & Architecture (5 Files)
- **`Constants.cs`** — Shared static constants (colors, patrol emissions).
- **`Utils.cs`** — Helper utility methods (`FindMeshInstance`, `CreateHoverLabel`, `GetSpawnPoints`).
- **`IDamageable.cs`** — Damage interface (`void TakeDamage(int amount, Node3D source = null)`).
- **`IInteractable.cs`** — Interactive world object interface with hover outlines and billboard text prompts.
- **`IPatrol.cs`** — AI patrol contract & `PatrolEntityState` enum (`Patrol`, `Search`, `Attack`).

#### Match Management, Networking, Audio & Announcer (6 Files)
- **`GameManager.cs`** (`Node`) — Server-authoritative match state machine, phase timers, victory/defeat/draw calculation, bounty coordinator, special drop spawner, music player, match accolade computations, and sync RPCs.
- **`NetworkManager.cs`** (`Autoload`) — Connection lifecycle, client readiness handshake, level loading, player instancing, rematch coordination.
- **`SteamManager.cs`** (`Autoload`) — GodotSteam wrapper for lobby creation, invite handling, rich presence advertising/discovery, SDR peer management, and persona queries.
- **`SettingsManager.cs`** (`static`) — Audio bus management (`Master`, `Music`, `SFX`, `Intercom`), graphics engine presets, shadows, SSR, SSAO, SSIL, volumetric fog, particle quality, and `user://settings.cfg` persistence.
- **`ManagerAnnouncer.cs`** (`Node`) — Store manager Mr. Henderson PA commentator, audio priority queue, phase announcements, multikills, and contextual roasts.
- **`ManagerEmotion.cs`** (`enum`) — Manager emotional states (`Neutral`, `Annoyed`, `Greedy`, `Panicked`, `Enraged`, `Megaphone`, `Smug`).

#### Player, Input, AI & UI (17 Files)
- **`UITheme.cs`** (`static`) — Central comic UI design engine, defining the supermarket comic color palette, typography loaders (`Bangers`, `Lilita One`), 3D extruded arcade buttons with tactile depression juice and audio triggers, comic card stylebox generators, price badges, and label formatting.
- **`ComicCrosshair.cs`** (`Control`) — Dynamic arcade crosshair with high-contrast ink borders, center pip, velocity/sprint spread adaptation, fastball charge meter, and interactive item targeting cues.
- **`PlayerController.cs`** (`CharacterBody3D`) — First-person movement, mouse look, raycasting, purchasing, throwing, fastball charging, mid-air batting/parrying, terrazzo powersliding, slipping mechanics, cart pushing, dynamic floor physics body pushing, melee strikes, consumable eating, perks, character model blend animations, bounty tagging, and HP sync.
- **`ShopperBot.cs`** (`CharacterBody3D`, implements `IDamageable`, `IPatrol`) — Autonomous AI shopper bot for offline solo practice with pathfinding navigation, shelf looting, weapon throwing, fastballs, and combat retaliation.
- **`PlayerPerk.cs`** — Perk enum and definitions (`BargainHunter`, `PowerArm`, `Tank`, `Scavenger`, `SpeedDemon`, `StickyFingers`).
- **`PlayerAudio.cs`** (`Node3D`) — 3D spatial player audio (footsteps, jumps, landings, powerslide skids, throw whooshes, bat clangs/cracks, pickup chimes, item switches).
- **`Health.cs`** — Health component (base 200 HP, Tank 260 HP) with heal/damage methods, damage grace damping window, and multiplayer sync.
- **`HealthBar.cs`** — Bottom-left comic health bar with thick ink border, dual-layer damage ghost trail bar, numeric readout, low-health alarm pulse, and perk badge.
- **`Inventory.cs`** — 5-slot (or 6-slot with Sticky Fingers) inventory manager, cycling, ammunition consumption, and ground loot dropping on death.
- **`InventoryBar.cs`** (`CanvasLayer`) — Bottom HUD conveyor hotbar with chunky 56x56 slots, price-sticker hotkey badges (`[1]`, `[2]`, `[3]`), golden neon selection pop, and item count tags.
- **`HitMarker.cs`** (`Control`) — Screen-center hit crosshair with procedural audio feedback.
- **`DamageOverlay.cs`** (`CanvasLayer`) — Damage vignette flash and directional damage indicators.
- **`GamePhaseHUD.cs`** (`CanvasLayer`) — Match status marquee cards, countdown timer, money tracker, perk modal (`[P]`), tutorial modal (`[H]`), settings menu (`[Esc]`), Mr. Henderson intercom comic cards, bounty notifications, end-of-match MVP accolades cards, and victory/defeat screen.
- **`ItemHoverBox.cs`** (`Control`) — Center 2D comic HUD card displaying item icon, title, price badge, damage, durability, healing, and prompt key.
- **`OnboardingContent.cs`** (`static`) — Shared rules and controls UI builder used by the Main Menu pre-match card and the in-game `[H]` modal.
- **`SpectatorHUD.cs`** (`CanvasLayer`) — Comic spectator overlay with death broadcast banner, player cycling controls, and elimination status.
- **`MainMenu.cs`** — Main menu UI controller (floating comic title banner, supermarket subtitle badge, 3D arcade buttons, Join A Friend in-game lobby list popup, Steam invite popups, pre-match onboarding cards).

#### Items, Combat & Weapons (13 Files)
- **`Product.cs`** (`RigidBody3D`, implements `IInteractable`) — Throwable and melee store items with price, damage, durability, healing, category trails, cached splatters, and impact physics.
- **`BananaPeel.cs`** (`RigidBody3D`, implements `IInteractable`) — Persistent slippery floor hazard deployed by throwing or consuming bananas, causing involuntary flails and spins.
- **`BoomboxLure.cs`** (`Node3D`) — Deployed musical party lure broadcasting rhythmic supermarket tunes that distract and aggro hazards.
- **`PotatoGun.cs`** (`Product`) — Pneumatic firearm with 6-round capacity, compressed air puff particles, muzzle audio, pump reloading, and inventory potato consumption for super-spuds.
- **`PotatoProjectile.cs`** (`RigidBody3D`) — High-velocity pneumatic potato projectile dealing 45–60 damage with mashed potato splatters and Groomba near-miss alerts.
- **`ReadyUp.cs`** (`StaticBody3D`, implements `IInteractable`) — In-world lobby start button triggering match start.
- **`ManagersSpecialDrop.cs`** (`StaticBody3D`, implements `IInteractable`, `IDamageable`) — Golden supply crate hazard with ceiling spotlight and rare weapon drops.
- **`CombatHitEffect.cs`** (`Node3D`) — Impact spark particles, omni flash light, and sound.
- **`FloatingDamageNumber.cs`** (`Node3D`) — Comic 3D floating damage and status popups ("POW!", "CRIT!", "K.O.!").
- **`SpecialSplatters.cs`** (`static`) — Specialized comedic product splatters (soap foam, soda fizz, crumbs, electric zaps, propane explosions, CO2 smoke screens).
- **`FruitSplatter.cs`** (`Node3D`) — Generic fruit impact burst with juice mist, pulp chunks, and fruit color tinting.
- **`WatermelonSplatter.cs`** (`Node3D`) — Multi-emitter watermelon impact burst (mist, juice splatter, rind chunks, seeds).
- **`Explosion.cs`** (`Node3D`) — Explosive blast effect for propane tanks and hazard detonations.

#### Arena Hazards & Interactive Environment (14 Files)
- **`ArenaZoneManager.cs`** (`Node3D`) — Shrinking BR safe zone ring with energy barrier visuals and hazard tick damage.
- **`LaserCamera.cs`** (`Area3D`) — Scanning security camera hazard with procedural 3D audio, laser targeting, spotlight cone, smoke blinding, and battle damage ticks.
- **`PatrolEnemy.cs`** (`CharacterBody3D`, implements `IDamageable`, `IPatrol`) — Base class for patrolling enemy AI.
- **`Groomba.cs`** (`PatrolEnemy`) — Patrolling robot vacuum with LED face display, exhaust trail, state navigation, disturbance investigation, floor suction, and contact damage.
- **`PossessedCart.cs`** (`CharacterBody3D`, implements `IDamageable`) — "Cartsferatu" possessed shopping cart hazard with windup, sprint charge, knockback inventory ejection, and stun mechanics.
- **`PushableCart.cs`** (`CharacterBody3D`, implements `IInteractable`, `IDamageable`) — Interactive steerable shopping cart with sprint boost, rolling SFX, ramming damage, and projectile shove launch.
- **`CashRegister.cs`** (`StaticBody3D`, implements `IDamageable`) — Destructible checkout register dispensing +$30 cash on impact with mechanical register chime and paper money FX.
- **`WarehouseDoors.cs`** (`Node3D`, implements `IDamageable`) — Spring-damped double-swing impact doors with push triggers, pass-through collision toggle, and damage impulses.
- **`WarehouseDoorLeaf.cs`** (`AnimatableBody3D`, implements `IDamageable`) — Individual swinging door leaf reporting physical damage to parent `WarehouseDoors`.
- **`AmbientAtmosphere.cs`** (`Node3D`) — Supermarket volumetric particle atmosphere controller (airborne dust motes, ceiling sprinklers, floor mist).
- **`CeilingSpeaker.cs`** (`Node3D`) — Spatial 3D ceiling speaker fixture for in-store music and announcements.
- **`StoreFluorescentLight.cs`** (`Node3D`) — Fluorescent light fixture supporting power toggling for blackout events.
- **`FlickeringLight.cs`** (`Node3D`) — Fluorescent fixture with randomized micro-stutter flickering bursts.
- **`EmergencyBeacon.cs`** (`Node3D`) — Pulsing red emergency warning beacon activated during blackout events.

#### Environment Dressing, Tools & Shaders (4 Files)
- **`SupermarketDressing.cs`** (`Node`) — Dynamic store branding, department overhead banners, hanging aisle signs, shelf price rails, and floor queue demarcation decals.
- **`ProceduralShelfFiller.cs`** (`Node3D`, `[Tool]`) — Server-authoritative and editor-previewable procedural merchandising system stocking 2,300+ products across 80 supermarket fixtures (100% fixture coverage, 0 bare shelves). Features multi-tier gondola discovery across all 4 shelf levels (1–4), multi-shelf cooler discovery (`CoolerShelf_1..3`) for glass reach-in refrigerators, freezer bunker stocking, apparel and produce table stocking, descending aisle precedence parsing (Aisles 1–12, H&B 1–4), calibrated 2–3 item merchandise clustering with 0.36m spacing, and cross-category catalog balance across all 37 supermarket products.
- **`StylizationHelper.cs`** (`static`) — Utilities and material caches for applying toon materials, diffuse ramps, and comic ink outlines.
- **`TestShooter.cs`** (`Node3D`) — Projectile test turret.

#### Ambient Events (`Scripts/AmbientEvents/` - 10 Files)
- **`AmbientEventManager.cs`** (`Node`) — Server-authoritative event scheduler and client synchronizer.
- **`IAmbientEvent.cs`** — Interface defining ambient event lifecycle.
- **`AmbientEventBase.cs`** — Base class for ambient events with helper utilities.
- **`LightsOutAmbientEvent.cs`** — Supermarket blackout event.
- **`PowerSurgeAmbientEvent.cs`** — Overloaded lighting surge event.
- **`LowGravityAmbientEvent.cs`** — Low gravity float event.
- **`SpeedFrenzyAmbientEvent.cs`** — High-speed sprint event.
- **`DenseFogAmbientEvent.cs`** — Volumetric aisle fog event.
- **`GroombaRageAmbientEvent.cs`** — Enraged Groomba speed/aggro event.
- **`ClearanceSaleAmbientEvent.cs`** — Blue Light Special (+50% player damage).
- **`SprinklerAmbientEvent.cs`** — Fire sprinkler malfunction with slippery floor physics.

---

### Scene Graph & Key Prefabs

- **Main Scene (`Scenes/MainMenu.tscn`)**: 3D diorama supermarket background with baked LightmapGI (`Bakes/MainMenu.lmbake`, `Bakes/MainMenu.exr`), animated Groomba, Potato Gun display, cereal box shelves, retro banded walls, Title, Host/Join buttons, dynamic `InviteContainer` for Steam invites, `FriendsPopup` modal for active friend lobbies, and settings indicators.
- **Store Arena Scene (`Scenes/StoreInterior.tscn`)**: Complete supermarket arena with perimeter wall coolers, reach-in refrigerators (`Refrigrator.tscn`), gondola aisles (14m & 24m), checkout lanes, self-checkout kiosks, produce island tables, customer service desk, pharmacy counter, fitting rooms, freezer bunkers, electronics display tables, interactive double-swing warehouse doors (`WarehouseDoors.tscn`), tall pallet racking storage (`warehouse_shelves.tscn`), volumetric particle atmosphere (`AmbientAtmosphere.tscn`), waving flags (`USFlag.tscn`), ceiling speakers, security cameras, emergency beacons, `Groomba`, `PossessedCart`, `GameManager`, `ArenaZoneManager`, `ManagerAnnouncer`, and `GamePhaseHUD`.
- **Prototype Scene (`Scenes/world.tscn`)**: Compact testing arena.
- **Player Prefab (`Prefabs/player.tscn`)**: Root `Player` (`CharacterBody3D`) $\to$ `CollisionShape3D`, `Head` $\to$ `Camera` $\to$ `RayCast3D` + `ItemHand`, `PlayerAudio`, `Sketchfab_Scene` (`Prefabs/PlayerModel.tscn`, rigged 3D stickman with `AnimationTree`), `NameCard` (`Label3D`), `CrossHair`, `HitMarker`, `ItemHoverBox`, `Inventory`, `InventoryBar`, `Health`, `HealthBar`, `Death`, `DamageOverlay`, `MultiplayerSynchronizer`.
- **Store Architecture Prefabs (`Prefabs/Store_*.tscn`)**: 20+ modular store components (`GondolaAisle`, `CheckoutLane`, `ProduceIslandTable`, `FluorescentLight`, `FreezerBunker`, `CartCorral`, `StorefrontEntrance`, `DeliServiceCounter`, etc.).
- **Shelf Stock Prefabs (`Prefabs/Stock/`)**: Pre-populated shelf layouts for canned goods, cereal boxes, detergents, apparel, bakery items, cooler drinks, and electronics.
- **Hazard & Drop Prefabs**: `Groomba.tscn`, `PossessedCart.tscn`, `PushableCart.tscn`, `LaserCamera.tscn`, `CeilingSpeaker.tscn`, `WarehouseDoors.tscn`, `warehouse_shelves.tscn`, `Refrigrator.tscn`, `ExitSign.tscn`, `AmbientAtmosphere.tscn`, `ManagersSpecialDrop.cs` (procedural).
- **Product Prefabs (`Prefabs/Products/`)**: 37 store product prefabs (36 throwables + `PotatoGun.tscn`).

---

## Key Directories

|Path|Purpose|
|---|---|
|`Scripts/`|All C# gameplay, AI, hazards, UI, audio, and networking code (59 root files)|
|`Scripts/AmbientEvents/`|Modular ambient event implementations (10 files)|
|`Scenes/`|`MainMenu.tscn` (3D diorama menu), `StoreInterior.tscn` (main gameplay arena), `world.tscn` (test arena)|
|`Prefabs/`|Core reusable prefabs: `player.tscn`, `PlayerModel.tscn`, `Groomba.tscn`, `PossessedCart.tscn`, `PushableCart.tscn`, `WarehouseDoors.tscn`, `warehouse_shelves.tscn`, `Refrigrator.tscn`, `AmbientAtmosphere.tscn`, `LaserCamera.tscn`, `CeilingSpeaker.tscn`, `ExitSign.tscn`, `DamageOverlay.tscn`, `ReadyUp.tscn`, `GamePhaseHUD.tscn`, `Death.tscn`, `Explosion.tscn`, `SmokeUp.tscn`, `PotatoProjectile.tscn`, `PotatoSplatter.tscn`, `WatermelonSplatter.tscn`, `FruitSplatter.tscn`, `Store_*.tscn`|
|`Prefabs/Products/`|37 store product prefabs (`Apple.tscn`, `Watermelon.tscn`, `Potato.tscn`, `PotatoGun.tscn`, `PropaneTank.tscn`, etc.)|
|`Prefabs/Stock/`|Pre-stocked shelf and display modules (`Stock_CerealShelf_12m.tscn`, `Stock_ProduceCrates.tscn`, etc.)|
|`Models/`|Blender `.blend`, `.glb`, and `.fbx` 3D model sources imported natively by Godot (`importer="scene"`)|
|`Animations/`|Player character animation clips (`idle.anim`, `walk.anim`, `run.anim`)|
|`Materials/`|`StandardMaterial3D` `.tres` assets with comic toon diffuse modes and color palettes|
|`Bakes/`|Baked lighting data: `StoreInterior.lmbake` & `.exr`, `MainMenu.lmbake` & `.exr` for LightmapGI|
|`Textures/`|PBR textures, UI elements, floor textures, and prototype grid textures|
|`Icons/`|UI hotbar icons for items (`appleicon.png`, `watermelon.png`, `potato.png`, etc.)|
|`Shaders/`|`outline.gdshader`, `ink_outline.gdshader`, `banded_wall.gdshader`, `WavingFlag.gdshader`, `damage_flash.gdshader`, `volumetric_cone.gdshader`, `toon_post_process.gdshader`|
|`Sounds/`|Sound effects library: `Music/` (soundtrack MP3s), `Footsteps/` (concrete walk/run steps), `Player/` (jump, land, throw, pickup), `store_chime.wav`, `potatogun_*.wav`|
|`Reports/`|HTML and markdown project improvement, audit, performance, and character design reports (`Mr_Henderson_Character_Hook_Report.md`, `Shopping_Wars_Improvement_Report.html`)|
|`addons/godotsteam/`|GodotSteam GDExtension native plugin binaries (Windows, Linux, macOS, Android)|
|`.godot/`|**Git-ignored.** Editor cache, imported binaries, shader cache, and .NET build output (`.godot/mono/temp/`)|

---

## Development Commands

Requires the **Godot 4.7 Mono/.NET build** and **.NET 8 SDK**.

```bash
# Run the game (editor auto-compiles C# on F5/run)
godot --path /path/to/shopping-wars

# Manual C# build
dotnet build "Shopping Wars.csproj"
# Output lands in .godot/mono/temp/bin/Debug/ (git-ignored), not repo root
```

- **Assembly name contains a space** — always quote `"Shopping Wars.csproj"` / `"Shopping Wars.sln"` on the command line.
- `.NET 8` (`net8.0`; `net9.0` for Android export). `RootNamespace` is `ShoppingWars`.
- Steam App ID: Default is `480` (Spacewar testing ID in `steam_appid.txt`).

---

## Code Conventions & Common Patterns

- **Wiring:** `[Export]` node paths set in scene files (`node_paths` in `.tscn`) with code fallbacks.
- **Input Actions:**
  - `move_forward/back/left/right` (WASD)
  - `jump` (Space), `sprint` (Shift), `crouch` (Ctrl / C - Terrazzo Powerslide)
  - `interact` (E), `drop_item` (Q)
  - `fire` (LMB - throw item)
  - `alt_fire` (RMB - melee strike / swing)
  - `R` (Eat/Drink consumable)
  - `P` (Perk selection modal)
  - `H` (Tutorial & controls guide)
  - `ui_cancel` / `Esc` (Match settings / pause menu)
  - `F2` (Debug test Mr. Henderson PA announcement)
  - `scroll_up/down`, `slot1`–`slot6` (keys 1–6)
- **Naming:** C# public members and `[Export]`s are PascalCase; private fields use underscore-prefix camelCase (`_heldItem`, `_targetPlayer`, `_isPowered`). Asset files are snake_case (`produce_table.tscn`, `apple_material.tres`) with product prefabs PascalCase (`Products/Apple.tscn`).
- **Authority & Multiplayer:**
  - Node names for player instances use Godot 32-bit peer IDs (`1`, `2`, etc.).
  - `PlayerController._EnterTree()` and `_Ready()` parse `Name` to set `SetMultiplayerAuthority(peerId)`.
  - Non-authority player clones queue-free local UI layers (`CanvasLayer`) in `_Ready()`.
  - Remote player and enemy movement is smoothed using `SyncPosition`/`SyncRotation` lerping in `_Process()`.
- **Interaction Pattern:** World interactables implement `IInteractable`. Player raycasting detects colliders as `IInteractable` and drives `ItemHoverBox` HUD cards rather than cluttered 3D labels.
- **Style:** 4-space indent, `using Godot;`, global namespace.

---

## Testing & QA

1. **Local Dual-Window Playtesting:**
   - Launch Instance 1 $\rightarrow$ click **Solo** (spawns AI bots "Bot Bob" and "Bot Karen") or run local server.
   - Launch Instance 2 $\rightarrow$ click **Join Local** to connect to `127.0.0.1:7000`.
2. **Steam Online Playtesting:**
   - Launch Host on Steam $\rightarrow$ click **Host Steam Lobby** (reviews pre-match onboarding guide).
   - Launch Client on another Steam account $\rightarrow$ click **Join A Friend** to view active friend matches, or accept invite via Steam overlay.
   - Client connects via Steam Datagram Relay (SDR), switches to `StoreInterior.tscn`, and spawns at designated `SpawnPoints`.
3. **Core Loop Verification:**
   - Players select perks (`[P]`) in the lobby (e.g. Tank for 260 HP, Bargain Hunter for 25% discounts).
   - Host interacts with `ReadyUp` button (`E`) to start Shopping phase countdown.
   - Mr. Henderson chimes over the ceiling speakers welcoming players.
   - Shopping phase countdown ticks down synchronously (50s); players buy items (`E`) deducting cash ($175 starting funds).
   - Hovering over items shows 2D comic `ItemHoverBox` with price, damage stats, and interaction prompts.
   - Battle Royale phase activates, lockdown alarm sounds:
     - Thrown items (`LMB`) and melee strikes (`RMB`) deal damage with floating damage numbers and hit markers. Rapid hits are cushioned by the damage grace window.
     - Powersliding (`Ctrl` / `C` while sprinting) slides across terrazzo wax; banana peels trip sprinting shoppers into spins.
     - Shopping carts can be steered and rammed into opponents; cash registers burst open for +$30 cash upon taking damage.
     - Healing items (`[R]`) restore HP.
     - Arena Safe Zone shrinks progressively over time, damaging players outside.
     - Slaying a player awards +35 HP, +$50 cash, and a 4s speed boost. Slaying 2+ players marks the player as a **$50 Bounty Target**.
     - Manager's Special Drop crate spawns under a spotlight beam with rare power weapons and cash.
     - Groomba patrols and attacks players on sight/damage with expressive face changes; Boombox lures hazards away.
     - Security cameras track with procedural lock-on and beam audio; Fire Extinguisher CO2 smoke clouds blind cameras.
     - Ambient events trigger dynamically with synchronized arena effects (blackouts, fog, speed frenzy, clearance sale, sprinklers, etc.).
     - Mr. Henderson roasts weapon eliminations and reacts to match events over the intercom HUD.
   - Players taking lethal damage trigger death overlay and drop their inventory as free ground loot.
   - Match concludes with Victory Royale / Defeat / Draw screen celebrating **End-of-Match MVP Accolades & Comic Superlatives**, allowing the host to trigger a full match rematch (with automatic cache invalidation) or players to return to the main menu.
