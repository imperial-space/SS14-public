preset-syndiebattle-title = SyndieBattle
preset-syndiebattle-description = Every player becomes an independent Syndicate agent. Buy equipment, hunt other agents, and return to battle through a deadly arena.

# SyndieBattle Redemption Machine
ent-SyndieBattleRedemptionMachine = redemption machine
    .desc = A machine with a slot suspiciously shaped like a PDA.

syndiebattle-kill-detail = { $killer } killed { $victim }. Location: { $location }.
syndiebattle-redemption-no-pda = It doesn't fit in the machine!
syndiebattle-redemption-no-uplink = The machine returned the PDA!
syndiebattle-redemption-own-pda = You can't recycle your own PDA!
syndiebattle-redemption-success = Your account has been credited with { $amount } TC!
syndiebattle-redemption-error = Failed to issue the reward
syndiebattle-redemption-repeat-kill = This PDA is marked as a repeat-kill reward and cannot be redeemed.
syndiebattle-spawn-protection-start = You are protected from damage and cannot attack for { $seconds } seconds.
syndiebattle-spawn-protection-end = Spawn protection has ended. Fight!
syndiebattle-round-end-title = [color=gold][font size=16][b]SyndieBattle Results[/b][/font][/color]
syndiebattle-round-end-winner-kills = [color=gold][b]Winner: { $name }[/b][/color] — reached the limit with { $kills } kills.
syndiebattle-round-end-winner-time = [color=gold][b]Winner at the time limit: { $name }[/b][/color] — { $kills } kills.
syndiebattle-rating-header = [color=deepskyblue][b]Combat Rankings[/b][/color]
syndiebattle-rating-entry = [b]{ $rank }. { $name }[/b] [color=#AAAAAA]({ $status }, { $time })[/color]
    Kills: [color=red]{ $kills }[/color] | Deaths: { $deaths } | Balance: [color=gold]{ $tc } TC[/color] | Spent: { $spentTc } | Stolen: { $stolenTc }
    Arena: { $arenaCompletions }/{ $arenaAttempts } | PDAs recycled: { $redeemedPdas } ([color=violet]{ $redeemedTc } TC[/color])
syndiebattle-survive-status-alive = Survived
syndiebattle-survive-status-dead = Died
syndiebattle-awards-header = [color=orange][b]Special Awards[/b][/color]
syndiebattle-award-first-death = [color=#FF7777]First Blood:[/color] { $name } — died at { $time }.
syndiebattle-award-spender = [color=gold]Big Spender:[/color] { $name } — spent { $tc } TC.
syndiebattle-award-thief = [color=red]Fortune Hunter:[/color] { $name } — stole { $tc } TC.
syndiebattle-award-survivor = [color=green]Survivor:[/color] { $name } — survived for { $time }.
syndiebattle-manifest-arena-award = [color=orange]Lava Marathoner:[/color] { $name } — arena completions: { $completions }, attempts: { $attempts }.
syndiebattle-manifest-redemption-award = [color=violet]Master Recycler:[/color] { $name } — PDAs destroyed: { $pdas }, TC earned: { $tc }.
syndiebattle-award-streak = [color=orangered]Unstoppable:[/color] { $name } — best streak: { $kills } kills.
syndiebattle-award-comeback = [color=deepskyblue]Comeback King:[/color] { $name } — received { $tc } TC in support after arena runs.
syndiebattle-award-efficient = [color=lightgreen]Efficient Killer:[/color] { $name } — { $kills } kills with { $tc } TC spent.
syndiebattle-redemption-pinpointer-target = redemption machine
syndiebattle-store-category-custom = SyndieBattle
syndiebattle-uwums-set-name = UWUMS bundle
syndiebattle-uwums-set-description = A UWUMS bundle... Did you seriously buy this?
syndiebattle-uwums-listing-name = UWUMS Bundle
syndiebattle-uwums-listing-description = A pink automatic rifle and four pink magazines. Its sounds will make your enemies' ears explode.
syndiebattle-night-vision-set-name = night vision bundle
syndiebattle-night-vision-set-description = A night vision bundle for those who don't like the dark.
syndiebattle-night-vision-listing-name = Night Vision Bundle
syndiebattle-night-vision-listing-description = Night vision goggles let you spot a clown approaching in the dark with a toy hammer.
syndiebattle-mjollnir-listing-name = Mjollnir
syndiebattle-mjollnir-listing-description = A weapon worthy of a god, capable of striking with the power of lightning. It crackles with barely contained energy.
syndiebattle-swat-helmet-listing-name = SWAT Helmet
syndiebattle-swat-helmet-listing-description = An extremely sturdy helmet with a red-and-black pattern, widely used by paramilitary organizations.
syndiebattle-captain-id-listing-name = Captain's ID Card
syndiebattle-captain-id-listing-description = An ID card with access to every area of the station.
syndiebattle-energy-katana-listing-name = Energy Katana
syndiebattle-energy-katana-listing-description = A katana filled with powerful energy.
syndiebattle-double-esword-listing-name = Double-Bladed Energy Sword
syndiebattle-double-esword-listing-description = A double-bladed energy sword. Feel the power!
syndiebattle-support-rig-listing-name = Syndicate Assault Squad Support RIG
syndiebattle-support-rig-listing-description = Reverse-engineered from the Ulysses RIG prototype. Increases the wearer's speed and provides strong protection against all damage types.
syndiebattle-redemption-pinpointer-listing-name = Redemption Machine Pinpointer
syndiebattle-redemption-pinpointer-listing-description = Points toward a redemption machine.

ent-UWUMSSetSyndieBattle = UWUMS bundle
    .desc = A UWUMS bundle... Did you seriously buy this?
ent-NVSetSyndieBattle = night vision bundle
    .desc = A night vision bundle for those who don't like the dark.
ent-SyndieBattleGhostRoleRespawn = arena spawn point
ent-MobSyndieBattleCatSyndy = Syndicat
    .desc = An explosive kitten.
ent-SyndieBattleTriggeredUltraCleanerGrenade = activated ultra-cleaning grenade
ent-SyndieBattleArenaCleanerSpawner = arena cleaner spawner
ent-SyndieBattlePDA = combat PDA
    .desc = A personal communicator for SyndieBattle.
ent-SyndieBattleStoreCartridge = combat store cartridge
    .desc = Opens the equipment store without an access code.
ent-PinpointerSyndieBattle = redemption pinpointer
ent-SyndieBattleWinObjective = Win SyndieBattle
    .desc = Be the first to reach the credited kill limit or top the rankings when time runs out.
ent-MindRoleSyndieBattle = SyndieBattle agent
syndiebattle-mode-goal = [color=red][b]SYNDIEBATTLE: every player is your enemy. Be the first to get { $killLimit } credited kills or top the rankings after { $minutes } minutes.[/b][/color]
syndiebattle-mode-rules = [color=orange][b]This is not an RP mode. Alliances, permanent teams, and coordinated hunts are forbidden. Spawn protection lasts { $seconds } seconds: you cannot take damage or attack. Participants are scattered across random locations on the station.[/b][/color]
syndiebattle-mode-guide = [color=yellow][b]QUICK GUIDE:[/b][/color] you start with { $initialTc } TC; each kill steals { $stealPercent }% of the victim's balance, up to { $maxSteal } TC; killing the leader grants an extra { $leaderReward } TC; after dying, complete the arena to return to battle with at least { $comebackTc } TC.

syndiebattle-leader-changed = [color=gold][b]{ $name } takes the lead with { $kills } kills! A bounty has been placed on their head.[/b][/color]
syndiebattle-leader-personal = [color=red][b]You are now the primary target.[/b][/color]
syndiebattle-kill-streak = [color=orangered][b]{ $name } is on a { $kills }-kill streak![/b][/color]
syndiebattle-repeat-kill-blocked = This repeat kill did not count. You can earn another reward from this target in { $minutes } minutes.
syndiebattle-time-remaining = [color=yellow][b]Time remaining: { $time }.[/b][/color]
syndiebattle-victory-kill-limit = [color=gold][font size=16][b]{ $name } wins by being the first to reach { $kills } kills![/b][/font][/color]
syndiebattle-victory-time-limit = [color=gold][font size=16][b]Time is up. { $name } wins with { $kills } kills![/b][/font][/color]

syndiebattle-killer-unknown-player = unknown player
syndiebattle-killer-environment = the environment
syndiebattle-killer-unknown = unknown cause
syndiebattle-location-unknown = unknown location

syndiebattle-antag-name = SyndieBattle agent
syndiebattle-antag-objective = Eliminate other agents and collect as many telecrystals as possible.
syndiebattle-role-name = SyndieBattle agent role
syndiebattle-role-subtype = SyndieBattle agent

syndiebattle-store-name = SyndieBattle store
syndiebattle-store-program-name = SyndieBattle Store
syndiebattle-store-program-description = Your personal equipment store. No access code required.
syndiebattle-store-program-balance-hint = Starting balance: 24 TC.
    Purchases appear next to you.
syndiebattle-store-program-redemption-hint = Turn in other agents' PDAs at redemption machines
    for extra TC.
syndiebattle-store-program-score-hint = The TC balance in your current PDA
    is included in the round results.
syndiebattle-store-program-open = Open Store

syndiebattle-respawn-title = Return to Battle
syndiebattle-respawn-description = You died. Complete the arena as a cat.
syndiebattle-respawn-route-hint = Reach the exit by following the lava route.
syndiebattle-respawn-repeat-hint = Died in the arena? Try again in 10 seconds.
syndiebattle-respawn-button = Enter Arena
syndiebattle-respawn-ready = Arena ready.
syndiebattle-respawn-cooldown = Re-entry available in
syndiebattle-respawn-cooldown-seconds = { $seconds } sec.
