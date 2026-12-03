# M3b Special weapons: scope

Goal and done condition: [roadmap, M3b](../roadmap.md#m3b-special-weapons). Marks: [Leads](AGENTS.md#leads).

## How the list was gathered

The list holds every weapon definition with `special = 1` that a unit definition of the four playable races
names in a `weapon<N>` key. A unit definition of a race is one whose `race` is `federation`, `klingon`, `romulan`, or
`borg`. The survey read every definition of the stock install (`assets.zfs` and `addon/`) through the engine's own
definition reader, with includes resolved, and found 134 such units and the 55 special weapons below. The scope names
definitions, keys, and the class labels and definition names that a key holds. It holds no numeric value or text of
the install other than those names: the engine reads the values from the install at run time
([ADR 0001](../adr/0001-read-original-files-at-runtime.md)).

A special weapon is defined by its `special` key, whatever its class label
([combat rules, "Special weapons"](../rules/combat-rules.md#special-weapons)). The map sandbox runs the Holding Beam
and the Auto-Assimilator (M3), and leaves out and reports every other one.

A row belongs to the milestone its Family column marks: M3, M5, or M9. Every row without such a mark belongs to M3b.

## The special weapons

The family is a first grouping by the ordnance's class label and the class anchors of the program index. An
investigation can move a weapon to another family. "None" in the ordnance columns means the weapon names no `ordName`.

| Weapon | Weapon class label | Ordnance | Ordnance class label | Carriers | Family |
|---|---|---|---|---|---|
| `gholdbm` | `toggleweapon` | `holdbm` | `holding_bm` | `bbattle` | forced motion (run by M3) |
| `hholdbm` | `toggleweapon` | `holdbm` | `holding_bm` | `blocutus` | forced motion (run by M3) |
| `gtracbm` | `toggleweapon` | `tracbm` | `tractor_bm` | `bconst`, `f6bconst`, `fconst`, `kconst`, `rconst` | forced motion |
| `gtracbmo` | `toggleweapon` | `tracbmo` | `tractor_bm` | `romega`, `romegaon` | forced motion |
| `grfield` | `cannon` | `rfield` | `rfield` | `kspecial` | forced motion |
| `grwave` | `cannon` | `rwave` | `repulsionwave` | `ksuper` | forced motion |
| `gbholeg` | `toggleweapon` | `bholeg` | `blackholecreator` | `rsuper` | forced motion |
| `gcorbom` | `reflectweapon` | none | none | `fbattle` | shields |
| `hcorbom` | `reflectweapon` | none | none | `fente` | shields |
| `gesconv` | `toggleweapon` | `esconv` | `esconverter` | `rspecial` | shields |
| `gfedrep` | `cannon` | `fedrep` | `fedrepairteam` | `fspecial` | shields |
| `gremod` | `cannon` | `remod` | `remodulation` | `bspecial` | shields |
| `gshieldh` | `areamissile` | `shieldh` | `shieldh` | `fspecial` | shields |
| `gshieldi` | `toggleweapon` | `shieldi` | `shieldinv` | `rbattle` | shields |
| `hshieldi` | `toggleweapon` | `shieldi` | `shieldinv` | `rsela` | shields |
| `gionstm` | `cannon` | `ionstm` | `ionstorm_tp` | `kspecial` | disabling |
| `gmanheim` | `launcher` | `manheim` | `manheimeffect` | `fspecial` | disabling |
| `hmanheim` | `launcher` | `manheim` | `manheimeffect` | `fprem`, `fpremnew` | disabling |
| `gmicro` | `areamissile` | `micro` | `micro` | `kspecial` | disabling |
| `gmyotron` | `areamissile` | `myotron` | `myotron` | `rcruise2` | disabling |
| `goverrid` | `cannon` | `overrid` | `override` | `bspecial` | disabling |
| `gposijam` | `areacannon` | `posijam` | `posijammer` | `rcruise1` | disabling |
| `gtempor` | `cannon` | `tempor` | `temporal` | `fprem`, `fpremnew`, `fsuperbl` | disabling |
| `gamine` | `minelayer` | `amine` | `antimine` | `fdestroy` | mines |
| `hamine` | `minelayer` | `amine` | `antimine` | `favenger` | mines |
| `gchainp` | `minelayer` | `chainp` | `chainpulsar` | `fcruise1` | mines |
| `gschainp` | `minelayer` | `chainp` | `chainpulsar` | `fspecial` | mines |
| `ggrvmine` | `minelayer` | `grvmine` | `gravmine` | `kdestroy` | mines |
| `gborgbor` | `toggleweapon` | `borgbor` | `borgbore` | `bcruise2` | boarding and crew (run by M3) |
| `gkcteam` | `launcher` | `kcteam` | `KlingonCommandoTeam` | `kcruise2` | boarding and crew |
| `gpsyblst` | `cannon` | `psyblst` | `PsychonicBlast` | `rspecial` | boarding and crew |
| `gkcloak` | `cloakingdevice` | none | none | `kcruise1`, `kdestroy`, `kmartok` | cloaking and detection (M9) |
| `grcloak` | `cloakingdevice` | none | none | `f6ente`, `rbattle`, `rcruise1`, `rcruise2`, `rdestroy`, `rscout`, `rsela`, `rsuper` | cloaking and detection (M9) |
| `hcloak` | `cloakingdevice` | none | none | `favenger` | cloaking and detection (M9) |
| `gpcloak` | `phasecloakdevice` | none | none | `rspecial` | cloaking and detection (M9) |
| `gdetectb` | `detectcloak` | none | none | `bscout`, `bsensor` | cloaking and detection (M9) |
| `gdetectf` | `detectcloak` | none | none | `fscout`, `fsensor` | cloaking and detection (M9) |
| `gdetectk` | `detectcloak` | none | none | `kscout`, `ksensor` | cloaking and detection (M9) |
| `gdetectr` | `detectcloak` | none | none | `rscout`, `rsensor` | cloaking and detection (M9) |
| `gminebm` | `cannon` | `minebm` | `minebm` | `bfreight`, `ffreight`, `kfreight`, `rfreight` | mining (M5) |
| `gselfdes` | `selfdestruct` | none | none | `bbattle`, `blocutus`, `f6ente`, `fbattle`, `fente`, `kbattle`, `rbattle` | self-destruct |
| `gdchant` | `areacannon` | `dchant` | `deathchant` | `kspecial` | other |
| `gf6trans` | `wormholegen` | none | none | `f6bsuper` | other |
| `gholoemt` | `areacannon` | `holoemt` | `holoemitter` | `rspecial` | other |
| `gmastran` | `wormholegen` | none | none | `bsuperbl` | other |
| `gnanites` | `cannon` | `nanites` | `nanitesordnance` | `bspecial` | other |
| `gpdlaser` | `PointDefenseLaser` | `pdlaser` | `PDLBeam` | `fspecial` | other |
| `gplasmac` | `launcher` | `plasmac` | `plasmacannon` | `kbattle` | other |
| `hplasmac` | `launcher` | `plasmac` | `plasmacannon` | `kmartok`, `ktoral` | other |
| `gpoleron` | `launcher` | `poleron` | `polerontorpedo` | `kcruise1` | other |
| `gregen` | `regeneration` | none | none | `bcruise1` | other |
| `gromspy` | `cannon` | `romspy` | `RomulanSpy` | `rdestroy` | other |
| `gtwarpd` | `transwarpconduit` | `twarpd` | `transwarpdrive` | `bdestroy` | other |
| `gutribm` | `cannon` | `utribm` | `utribeam` | `bspecial` | other |
| `gwcover` | `areacannon` | `wcover` | `warpcoreoverload` | `fcruise2` | other |

The cloaking devices and the cloak detection belong to [M9](../roadmap.md#m9-fog-of-war), and the freighter's mining
beam belongs to [M5](../roadmap.md#m5-dilithium-loop). M3b plans none of them.

## The first family

Forced motion comes first. [forced-motion.md](../rules/forced-motion.md) already records the tractor beam, the
repulsion field, and the repulsion wave from `Armada.exe`, and the sandbox already runs the motion state they act on.

## Leads

### Every special weapon

- `0x509bd0`, the firing routine: a special weapon fires only while its switch is on and its unit's special energy
  covers the shot's cost, which each shot spends: known
  ([combat rules, "Firing"](../rules/combat-rules.md#firing)).
- `0x5053a0` (`WeaponClass_Load`) reads the weapon-level keys `specialEnergyCost`, `toggle`, `needTarget`, and
  `regularWeaponDelay` beside `special` and `buttonSlot`
  ([program index, "ODF keys"](../rules/program-index.md#odf-keys)). They likely decide the switch, the target a
  weapon needs, and a delay against the unit's ordinary weapons. likely
- `0x504a00`, a method of `ToggleWeaponClass`, reads `needTarget`. likely
- `0x45fea0` (`CraftClass_Load`) reads `alwaysUseSpecialWeapons`, likely the switch of a unit that fires its special
  weapons by itself. likely
- The special flags 0x564100–0x5648b0 and the timed effects 0x55ef00–0x563a00 hold the effects a special leaves on a
  unit ([program index, "Special weapons and timed effects"](../rules/program-index.md#special-weapons-and-timed-effects)).
  guess

### Forced motion

- The tractor beam (`0x4e7b00`, `0x4e7df0`, `0x4e7fb0`), the repulsion field (`0x4e42f0`, `0x4e44a0`), the repulsion
  wave (`0x4e5080`), and the Holding Beam's hold: known ([forced-motion](../rules/forced-motion.md)).
- `0x4e4a80`, the repulsion wave's push, for which the index found no reference: known
  ([forced-motion, "Repulsion wave and shockwave cannon"](../rules/forced-motion.md#repulsion-wave-and-shockwave-cannon)).
- `0x4d9c50`, called by `BlackHoleCreatorClass`, reads the black hole creator's growth and size keys. likely

### Shields

- The Energy Shield Converter (`0x4dc9c0`), the Shield Inversion (`0x4e5da0`), and the Shield Remodulation
  (`0x5623f0`): known ([shield-effects, "Other effects of the same object"](../rules/shield-effects.md#other-effects-of-the-same-object)).
- `0x4e5f80`, a method of `ShieldInversionClass`, reads `drainRate`. likely
- `0x4dd260`, a method of `FedRepairTeamClass`, reads `shieldsReturned`. likely
- `0x504440`, a method of `ReflectWeaponClass`, reads `reflectBeam` and `reflectMissile`. likely
- The class behind `shieldh` has no row in the program index; it lies in 0x4d9010–0x4e9350. guess

### Disabling

- `0x561290`, the timed disable: known ([forced-motion, "Motion state"](../rules/forced-motion.md#motion-state)).
- `0x4dfe00`, the Manheim effect: known
  ([shield-effects, "Other effects of the same object"](../rules/shield-effects.md#other-effects-of-the-same-object)).
- `0x4dfb40`, a method of `ManheimEffectClass`, reads `effectTimer`. likely
- `0x4dbb30`, called by `ComputerOverrideClass`, reads the system durations of the override. likely
- `0x4de710`, a method of `IonStormTorpedoClass`, reads `objectName`, likely the ion storm the torpedo leaves. likely
- `0x4e0190`, called by `MicroOrganismClass`, reads `specialEnergyDelay` and `specialEnergyDrainRate`. likely
- The classes behind `myotron`, `posijammer`, and `temporal` have no row in the program index; they lie in
  0x4d9010–0x4e9350. guess

### Mines

- `0x4dd720`, the gravity mine's hit, and `0x560a60`, its slow effect: known
  ([forced-motion, "What does not move a ship"](../rules/forced-motion.md#what-does-not-move-a-ship)).
- `0x4dd5f0`, a method of `GravityMineClass`, reads `slowPercent`. likely
- `0x4daf90`, a method of `ChainPulsarClass`, reads the chain keys, and `0x4e9bc0`, called by `ChainPulsarClass`, its
  homing keys. likely
- `0x4e9940`, called by `AntiMatterMineClass`, reads `detectRadius`, `omegaTurn`, and `shotAccel`. likely

### Boarding and crew

- The Auto-Assimilator (`0x4da590`) and the boarding party: known
  ([combat rules, "The Auto-Assimilator"](../rules/combat-rules.md#the-auto-assimilator)).
- `0x4defa0`, called by `KlingonCommandoTeamClass`, reads the commando team's `partySize` and timing keys. likely
- `0x4e3b10`, a method of `PsychonicBlastClass`, reads `percentage`. likely

### Cloaking and detection (M9)

- `0x5038d0`, called by `CloakingDeviceClass`, `0x504160`, a method of `PhaseCloakDeviceClass`, and `0x503b20`, a
  method of `DetectCloakClass`: their key readers. likely
- The cloaking of 0x462d80–0x469a40 and the cloak fog of 0x446d70–0x44a7e0 are M9's own ranges
  ([roadmap, M9](../roadmap.md#m9-fog-of-war)).

### Mining (M5)

- `0x4e06e0`, a method of `MiningBeamClass`, reads the beam model's scales. likely
- The freighter and the mining station are [M5's scope](m5-dilithium-loop.md).

### Self-destruct

- `0x508fc0`, the self-destruct's countdown: known
  ([forced-motion, "What does not move a ship"](../rules/forced-motion.md#what-does-not-move-a-ship)).
- `0x508e40`, a method of `SelfDestructClass`, reads `radius` and `timer`. likely

### Other

- A shot of `plasmacannon` flies as a torpedo: known ([combat rules, "Shots"](../rules/combat-rules.md#shots)).
- A shot of `polerontorpedo` flies as a torpedo in the sandbox: known as a stand-in
  ([combat rules, "Shots"](../rules/combat-rules.md#shots)). The class behind poleron torpedoes is an open question there.
- `0x4dc570`, called by `DeathChantClass`, reads its modifiers. likely
- `0x4e0fd0`, called by `NanitesClass`, reads the nanites' timing and movement keys. likely
- `0x504760`, a method of `RegenerationWeaponClass`, reads `regenModifier`. likely
- `0x505e90`, a method of `WormholeGeneratorClass`, reads `drainRate`, `lifetime`, and `wormholeID`. likely
- `0x4e8460`, a method of `TranswarpDriveClass`, reads `initialDistance` and `scaleSize`. likely
- `0x4e8a90`, called by `UtritiumBeamClass`, reads `objectName`, `scaleCount`, and `scaleValue`. likely
- The classes behind `holoemitter`, `PDLBeam`, `RomulanSpy`, and `warpcoreoverload` have no row in the program index;
  they lie in 0x4d9010–0x4e9350. guess
