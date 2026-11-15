namespace ArnoSc.Panel;

/// <summary>How a button presses its keys. A toggle taps and lights its lamp on the phone; a hold
/// keeps the keys down while the finger is on it, for the game's hold-to-use actions.</summary>
public enum Kind { Tap, Hold, Toggle }

/// <summary>One game action the panel has a button for. Map and Id are the game's names for it,
/// as in actionmaps.xml. Guarded buttons sit under a cover that has to be opened first. Also
/// lists other pages the button shows on, sharing its lamp. A toggle with SetOn and SetOff names the
/// game's separate on and off actions (in the same map): once both have keys, the button presses
/// the one its lamp asks for, so the lamp can't drift from the ship.</summary>
public sealed record GameAction(string Page, string Map, string Id, string Label, Kind Kind, string Default, string Icon, bool Guarded = false, string[]? Also = null, string? SetOn = null, string? SetOff = null)
{
    public bool On(string page) => Page == page || Also?.Contains(page) == true;
}

public sealed record Page(string Id, string Name);

public static class Catalog
{
    /// <summary>The page whose buttons you choose yourself, on the phone; first, so it opens there once filled.</summary>
    public const string Custom = "custom";

    public static readonly Page[] Pages =
    [
        new(Custom, "Custom"),
        new("flight", "Flight"), new("power", "Power"), new("combat", "Combat"), new("systems", "Systems"), new("work", "Mining & Salvage"), new("crew", "Crew")
    ];

    // Defaults from the game's own Data\Libs\Config\defaultProfile.xml (4.x, November 2026). A space means unbound.
    public static readonly GameAction[] Actions =
    [
        // First, so they lead the Flight page as well as the Power page.
        new("power", "spaceship_power", "v_power_toggle", "Power", Kind.Toggle, "u", "power", Also: ["flight"], SetOn: "v_power_set_on", SetOff: "v_power_set_off"),
        new("power", "spaceship_power", "v_power_toggle_thrusters", "Engines", Kind.Toggle, "i", "thruster", Also: ["flight"], SetOn: "v_power_set_thrusters_on", SetOff: "v_power_set_thrusters_off"),

        new("flight", "spaceship_general", "v_flightready", "Flight Ready", Kind.Tap, "ralt+r", "ready"),
        new("flight", "spaceship_movement", "v_toggle_landing_system", "Landing Gear", Kind.Toggle, "n", "gear", SetOn: "v_deploy_landing_system", SetOff: "v_retract_landing_system"),
        new("flight", "spaceship_movement", "v_atc_request", "Request Landing", Kind.Tap, "lalt+n", "tower"),
        new("flight", "spaceship_movement", "v_master_mode_cycle_long", "NAV / SCM", Kind.Hold, "b", "mode"),
        new("flight", "spaceship_movement", "v_ifcs_vector_decoupling_toggle", "Decoupled", Kind.Toggle, "c", "decouple", SetOn: "v_ifcs_vector_decoupling_on", SetOff: "v_ifcs_vector_decoupling_off"),
        new("flight", "spaceship_movement", "v_lock_rotation", "Lock Rotation", Kind.Toggle, "rshift", "lock"),

        new("power", "spaceship_power", "v_power_toggle_shields", "Shields", Kind.Toggle, "o", "shield", SetOn: "v_power_set_shields_on", SetOff: "v_power_set_shields_off"),
        new("power", "spaceship_power", "v_power_toggle_weapons", "Weapons", Kind.Toggle, "p", "gun", SetOn: "v_power_set_weapons_on", SetOff: "v_power_set_weapons_off"),
        new("power", "spaceship_power", "v_engineering_assignment_weapons_increase", "Weapons +", Kind.Tap, "f5", "up"),
        new("power", "spaceship_power", "v_engineering_assignment_engine_increase", "Engines +", Kind.Tap, "f6", "up"),
        new("power", "spaceship_power", "v_engineering_assignment_shields_increase", "Shields +", Kind.Tap, "f7", "up"),
        new("power", "spaceship_power", "v_engineering_assignment_weapons_decrease", "Weapons −", Kind.Tap, "f5+lalt", "down"),
        new("power", "spaceship_power", "v_engineering_assignment_engine_decrease", "Engines −", Kind.Tap, "f6+lalt", "down"),
        new("power", "spaceship_power", "v_engineering_assignment_shields_decrease", "Shields −", Kind.Tap, "f7+lalt", "down"),
        new("power", "spaceship_power", "v_engineering_assignment_reset", "Reset Power", Kind.Tap, "f8", "reset"),
        new("power", "spaceship_power", "v_power_throttle_up", "Power Up", Kind.Tap, "f10", "up"),
        new("power", "spaceship_power", "v_power_throttle_down", "Power Down", Kind.Tap, "f9", "down"),

        new("combat", "spaceship_targeting_advanced", "v_target_cycle_hostile_fwd", "Next Hostile", Kind.Tap, "5", "target"),
        new("combat", "spaceship_targeting_advanced", "v_target_cycle_attacker_fwd", "Next Attacker", Kind.Tap, "4", "target"),
        new("combat", "spaceship_targeting_advanced", "v_target_cycle_in_view_fwd", "Next In View", Kind.Tap, "t", "target"),
        new("combat", "spaceship_targeting_advanced", "v_target_cycle_subitem_fwd", "Next Subtarget", Kind.Tap, "r", "subtarget"),
        new("combat", "spaceship_targeting", "v_target_toggle_pin_index_1", "Pin Target", Kind.Tap, "lalt+1", "pin"),
        new("combat", "spaceship_targeting", "v_target_unlock", "Unlock Target", Kind.Tap, "lalt+t", "unlock"),
        new("combat", "spaceship_weapons", "v_weapon_gimbals_state_toggle", "Gimbal Lock", Kind.Toggle, "g", "gimbal", SetOn: "v_weapon_gimbals_state_set_locked", SetOff: "v_weapon_gimbals_state_set_unlocked"),
        new("combat", "spaceship_missiles", "v_weapon_increase_max_missiles", "Missiles +1", Kind.Tap, "g", "missile"),
        new("combat", "spaceship_missiles", "v_weapon_reset_max_missiles", "Reset Missiles", Kind.Tap, "lalt+g", "reset"),
        new("combat", "spaceship_defensive", "v_weapon_countermeasure_decoy_launch", "Decoy", Kind.Tap, "h", "flare"),
        new("combat", "spaceship_defensive", "v_weapon_countermeasure_noise_launch", "Noise", Kind.Tap, "j", "noise"),
        new("combat", "spaceship_radar", "v_invoke_ping", "Radar Ping", Kind.Hold, "tab", "ping"),
        new("combat", "turret_movement", "turret_remote_cycle_prev", "Turret Back", Kind.Tap, "a", "turretback"),
        new("combat", "turret_movement", "turret_remote_cycle_next", "Turret Next", Kind.Tap, "d", "turretnext"),

        new("systems", "lights_controller", "v_lights", "Lights", Kind.Toggle, "l", "light", SetOn: "v_lights_on", SetOff: "v_lights_off"),
        new("systems", "seat_general", "v_light_amplification_toggle", "Night Vision", Kind.Toggle, "ralt+l", "eye", SetOn: "v_light_amplification_on", SetOff: "v_light_amplification_off"),
        new("systems", "spaceship_general", "v_open_all_doors", "Open Doors", Kind.Tap, " ", "door"),
        new("systems", "spaceship_general", "v_close_all_doors", "Close Doors", Kind.Tap, " ", "door"),
        new("systems", "spaceship_general", "v_toggle_all_doorlocks", "Door Locks", Kind.Toggle, " ", "lock"),
        new("systems", "spaceship_general", "v_toggle_all_portlocks", "Port Locks", Kind.Toggle, "ralt+k", "lock"),
        new("systems", "seat_general", "v_toggle_scan_mode", "Scan Mode", Kind.Tap, "v", "scan"),
        new("systems", "spaceship_hud", "visor_wipe", "Wipe Visor", Kind.Tap, "lalt+x", "wipe"),
        new("systems", "spaceship_hud", "mobiglas", "mobiGlas", Kind.Tap, "f1", "glass"),
        new("systems", "spaceship_hud", "v_starmap", "Star Map", Kind.Tap, "f2", "map"),

        new("work", "seat_general", "v_cycle_industrial_mode", "Mining / Salvage", Kind.Tap, "m", "mode"),
        new("work", "spaceship_mining", "v_mining_use_consumable1", "Module 1", Kind.Tap, "lalt+1", "module"),
        new("work", "spaceship_mining", "v_mining_use_consumable2", "Module 2", Kind.Tap, "lalt+2", "module"),
        new("work", "spaceship_mining", "v_mining_use_consumable3", "Module 3", Kind.Tap, "lalt+3", "module"),
        new("work", "spaceship_mining", "v_jettison_volatile_cargo", "Jettison Volatile", Kind.Tap, "lalt+j", "jettison", Guarded: true),
        new("work", "spaceship_salvage", "v_salvage_toggle_gimbal_mode", "Salvage Gimbal", Kind.Toggle, "g", "gimbal"),
        new("work", "spaceship_salvage", "v_salvage_focus_all_heads", "All Heads", Kind.Tap, "lalt+s", "heads"),
        new("work", "spaceship_salvage", "v_salvage_toggle_fire_fracture", "Fracture", Kind.Toggle, "ralt+w", "fracture"),
        new("work", "spaceship_salvage", "v_salvage_toggle_fire_disintegrate", "Disintegrate", Kind.Toggle, "ralt+s", "beam"),

        new("crew", "spaceship_target_hailing", "v_target_hail", "Hail Target", Kind.Tap, "9", "hail"),
        new("crew", "player_emotes", "emote_cs_yes", "Yes", Kind.Tap, "np_4", "yes"),
        new("crew", "player_emotes", "emote_cs_no", "No", Kind.Tap, "np_6", "no"),
        new("crew", "player_emotes", "emote_cs_forward", "Forward", Kind.Tap, "np_5", "up"),
        new("crew", "player_emotes", "emote_cs_stop", "Stop", Kind.Tap, "np_2", "stop"),
        new("crew", "seat_general", "v_emergency_exit", "Emergency Exit", Kind.Tap, "u+lshift", "exit", Guarded: true),
        new("crew", "seat_general", "v_eject", "Eject", Kind.Tap, "ralt+y", "eject", Guarded: true),
        new("crew", "spaceship_general", "v_self_destruct", "Self Destruct", Kind.Hold, "backspace", "skull", Guarded: true)
    ];

    public static GameAction? Find(string id) => Actions.FirstOrDefault(a => a.Id == id);

    /// <summary>The on and off actions behind the toggles above, which the game leaves unbound. They
    /// aren't buttons of their own; they're listed on the PC so they can be given keys.</summary>
    public static readonly GameAction[] Switches = Actions.Where(a => a.SetOn != null).SelectMany(a => new[]
    {
        new GameAction("", a.Map, a.SetOn!, a.Label + (a.Id == "v_toggle_landing_system" ? " down" : " on"), Kind.Tap, " ", a.Icon),
        new GameAction("", a.Map, a.SetOff!, a.Label + (a.Id == "v_toggle_landing_system" ? " up" : " off"), Kind.Tap, " ", a.Icon)
    }).ToArray();
}
