# Combat guide

## Controls

| Action | Desktop | Laptop (no mouse) |
|---|---|---|
| Move | WASD or arrows | WASD |
| Sprint (hold), jump | Shift, Space | Left Shift, Space |
| Jab, cross | Left mouse or J, right mouse or K | J, K |
| Overhand | U | I |
| Front kick, roundhouse | Q, E | U, O |
| Headbutt | T | Y |
| Block (hold) | Left Alt or B | N or M |
| Dodge (+ move direction, none = duck) | Left Ctrl or C | V |
| Grab left, right (hold) | F, G | L (both hands) |
| Lift, throw | R | H |
| Taunt | X | X |

A gamepad works too. The Controls page in the menu changes every key, and the pause menu lists what is set now.

- Holding someone with both hands: any punch or kick becomes a clinch knee.
- Held by somebody: every press of an attack, jump or dodge loosens the grip. About ten quick presses get you out.
- Knocked out: mash punch, heavy, kick, headbutt or jump to wake up sooner.
- Test keys in the two sandbox scenes: F5 to F11 and Backspace.

## What the rules do

| Rule | With the default numbers |
|---|---|
| Health | 100. It does not come back by itself |
| Knockout | At 0 health, or from one hit of 40 or more. Lasts 2 s, longer after recent knockouts and very hard hits, at most 6 s |
| Mashing | Each press saves 0.12 s, up to 10 presses per second, never below about 0.8 s |
| Damage % | Everything a fighter has taken since the start of the round. The higher it is, the further hits and throws send it |
| Hit-stop | Hits of 9 damage or more freeze the game for 2 to 4 frames |
| On the floor | No damage, only a small nudge |
| Waking up | 60 health (less after repeated knockouts, at least 35), then 3.5 s with 60 % less damage, half the knockback and no one-hit knockout |
| Plain fall | Back up after 0.8 s, or as soon as the body stops sliding. Health stays as it was |
| Block | 65 % less damage and knockback from the front 120 degrees. Half walking speed. Costs 1.2 stamina per point of damage |
| Guard break | An empty stamina bar opens the guard: a stagger and 1.2 s without a block |
| Dodge | About 1 m in 0.25 s. The first 0.18 s remove 85 % of damage and knockback. Costs 12 stamina, ready again after 0.7 s |
| Stamina | 100. A full bar is about 7 s of sprinting. It returns fastest while standing still, slowest while blocking |
| Tired | Strikes slow down below 35 stamina, to 60 % speed at 0. After running empty you cannot sprint until 20 is back |

You cannot block or dodge while striking, grabbing, in the air or knocked out.

## Which asset to edit

Health, stamina, block, dodge and knockouts are in one asset:

1. In the Project window choose **Create > Brawler > Health And Stamina Settings**.
2. Select the fighter. If it has no **Health Stamina Controller**, add it with Add Component.
3. Drag the asset into its **Settings** slot. An empty slot uses the defaults.

Strikes use **Brawler/Strike** assets collected in a **Strike Library**, grabs use **Grab Settings**, and general floppiness is in the muscle profiles (see `Tuning_Guide.md`).

| I want | Asset | Change |
|---|---|---|
| Longer fights | Health And Stamina Settings | Max Health up |
| Fewer one-hit knockouts | Health And Stamina Settings | Instant KO Damage up |
| Shorter waits on the floor | Health And Stamina Settings | KO Seconds and KO Seconds Per Recent KO down |
| Stronger blocking | Health And Stamina Settings | Block Reduction up, Block Cost Per Damage down |
| Easier dodging | Health And Stamina Settings | Dodge Window up |
| Longer sidestep | Health And Stamina Settings | Dodge Speed up |
| More running | Health And Stamina Settings | Sprint Drain down |
| No bullying after a wake-up | Health And Stamina Settings | Protection Seconds up |
| Harder punches | Strike | Base Damage and Max Damage up |
| Bigger knockback | Strike | Knockback up (60 staggers, 350 knocks down) |
| Stronger grip | Grab Settings | Hold Drain down, Mash Grip down |

Change one number at a time, by about 20 %, then press Play.
