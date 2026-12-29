using System.Globalization;

namespace AshtaPrint.Kern;

/// <summary>Verständliche Namen für Curas interne Einstellungen, zum Beispiel „Haftung: Brim“ statt „adhesion_type: brim“.</summary>
public static class CuraNamen
{
    /// <summary>Je Zeile: Name in Cura | Anzeige | Einheit.</summary>
    private const string Tabelle = """
        layer_height|Schichthöhe|mm
        layer_height_0|Höhe der ersten Schicht|mm
        line_width|Linienbreite|mm
        wall_line_width|Linienbreite der Wände|mm
        wall_line_width_0|Linienbreite der Außenwand|mm
        wall_line_width_x|Linienbreite der Innenwände|mm
        skin_line_width|Linienbreite oben und unten|mm
        infill_line_width|Linienbreite der Füllung|mm
        support_line_width|Linienbreite der Stützen|mm
        initial_layer_line_width_factor|Linienbreite der ersten Schicht|%
        wall_thickness|Wanddicke|mm
        wall_line_count|Wände|
        optimize_wall_printing_order|Reihenfolge der Wände optimieren|
        inset_direction|Reihenfolge der Wände|
        alternate_extra_perimeter|Zusatzwand in jeder zweiten Schicht|
        fill_outline_gaps|Dünne Wände drucken|
        xy_offset|Maßkorrektur waagerecht|mm
        xy_offset_layer_0|Maßkorrektur der ersten Schicht|mm
        hole_xy_offset|Maßkorrektur für Löcher|mm
        z_seam_type|Lage der Naht|
        z_seam_position|Naht am Druck|
        z_seam_corner|Naht an Kanten|
        top_bottom_thickness|Dicke oben und unten|mm
        top_thickness|Dicke oben|mm
        top_layers|Schichten oben|
        bottom_thickness|Dicke unten|mm
        bottom_layers|Schichten unten|
        initial_bottom_layers|Erste Schichten unten|
        top_bottom_pattern|Muster oben und unten|
        top_bottom_pattern_0|Muster der ersten Schicht|
        skin_monotonic|Oben und unten gleichmäßig drucken|
        skin_overlap|Überlappung oben und unten mit der Wand|%
        ironing_enabled|Oberseite glätten|
        ironing_only_highest_layer|Nur die oberste Schicht glätten|
        ironing_flow|Materialfluss beim Glätten|%
        speed_ironing|Tempo beim Glätten|mm/s
        infill_sparse_density|Füllung|%
        infill_line_distance|Linienabstand der Füllung|mm
        infill_pattern|Füllmuster|
        zig_zaggify_infill|Fülllinien verbinden|
        infill_multiplier|Fülllinien vervielfachen|
        infill_wall_line_count|Zusätzliche Wände um die Füllung|
        infill_overlap|Überlappung der Füllung mit der Wand|%
        infill_sparse_thickness|Schichtdicke der Füllung|mm
        gradual_infill_steps|Stufen der Füllung|
        infill_before_walls|Füllung vor den Wänden drucken|
        infill_support_enabled|Füllung nur als Stütze|
        material_print_temperature|Düse eingestellt|°C
        material_print_temperature_layer_0|Düse eingestellt, erste Schicht|°C
        material_initial_print_temperature|Düse zu Beginn|°C
        material_final_print_temperature|Düse am Ende|°C
        material_bed_temperature|Bett eingestellt|°C
        material_bed_temperature_layer_0|Bett eingestellt, erste Schicht|°C
        material_flow|Materialfluss|%
        wall_material_flow|Materialfluss der Wände|%
        wall_0_material_flow|Materialfluss der Außenwand|%
        wall_x_material_flow|Materialfluss der Innenwände|%
        skin_material_flow|Materialfluss oben und unten|%
        infill_material_flow|Materialfluss der Füllung|%
        support_material_flow|Materialfluss der Stützen|%
        material_flow_layer_0|Materialfluss der ersten Schicht|%
        material_shrinkage_percentage|Ausgleich für Schrumpfen|%
        speed_print|Drucktempo|mm/s
        speed_infill|Tempo der Füllung|mm/s
        speed_wall|Tempo der Wände|mm/s
        speed_wall_0|Tempo der Außenwand|mm/s
        speed_wall_x|Tempo der Innenwände|mm/s
        speed_topbottom|Tempo oben und unten|mm/s
        speed_support|Tempo der Stützen|mm/s
        speed_support_infill|Tempo der Stützenfüllung|mm/s
        speed_support_interface|Tempo der Trennschicht an Stützen|mm/s
        speed_travel|Tempo der Leerfahrten|mm/s
        speed_layer_0|Tempo der ersten Schicht|mm/s
        speed_print_layer_0|Drucktempo der ersten Schicht|mm/s
        speed_travel_layer_0|Leerfahrten in der ersten Schicht|mm/s
        skirt_brim_speed|Tempo von Skirt und Brim|mm/s
        speed_z_hop|Tempo beim Anheben der Düse|mm/s
        speed_slowdown_layers|Langsame Schichten am Anfang|
        acceleration_enabled|Beschleunigung steuern|
        acceleration_print|Beschleunigung beim Drucken|mm/s²
        acceleration_wall|Beschleunigung der Wände|mm/s²
        acceleration_wall_0|Beschleunigung der Außenwand|mm/s²
        acceleration_travel|Beschleunigung der Leerfahrten|mm/s²
        acceleration_layer_0|Beschleunigung der ersten Schicht|mm/s²
        jerk_enabled|Ruck steuern|
        jerk_print|Ruck beim Drucken|mm/s
        jerk_travel|Ruck bei Leerfahrten|mm/s
        retraction_enable|Rückzug|
        retract_at_layer_change|Rückzug beim Schichtwechsel|
        retraction_amount|Rückzugsweg|mm
        retraction_speed|Rückzugstempo|mm/s
        retraction_retract_speed|Tempo beim Zurückziehen|mm/s
        retraction_prime_speed|Tempo beim Vorschieben|mm/s
        retraction_extra_prime_amount|Zusätzliches Material nach dem Rückzug|mm³
        retraction_min_travel|Rückzug ab einem Weg von|mm
        retraction_count_max|Rückzüge höchstens|
        retraction_combing|Leerfahrten im Druck halten|
        retraction_combing_max_distance|Leerfahrt ohne Rückzug höchstens|mm
        travel_retract_before_outer_wall|Rückzug vor der Außenwand|
        travel_avoid_other_parts|Gedrucktes bei Leerfahrten umfahren|
        travel_avoid_supports|Stützen bei Leerfahrten umfahren|
        travel_avoid_distance|Abstand beim Umfahren|mm
        retraction_hop_enabled|Düse beim Rückzug anheben|
        retraction_hop_only_when_collides|Nur über Gedrucktem anheben|
        retraction_hop|Düse anheben um|mm
        cool_fan_enabled|Lüfter|
        cool_fan_speed|Lüfter eingestellt|%
        cool_fan_speed_min|Lüfter mindestens|%
        cool_fan_speed_max|Lüfter höchstens|%
        cool_fan_speed_0|Lüfter in der ersten Schicht|%
        cool_fan_full_at_height|Voller Lüfter ab Höhe|mm
        cool_fan_full_layer|Voller Lüfter ab Schicht|
        cool_min_layer_time_fan_speed_max|Lüfter höher bei Schichten unter|s
        cool_min_layer_time|Mindestzeit je Schicht|s
        cool_min_speed|Tempo mindestens|mm/s
        cool_lift_head|Druckkopf zum Kühlen anheben|
        support_enable|Stützen|
        support_structure|Art der Stützen|
        support_type|Stützen stehen|
        support_angle|Stützen ab Überhang|°
        support_pattern|Muster der Stützen|
        support_wall_count|Wände der Stützen|
        zig_zaggify_support|Stützlinien verbinden|
        support_infill_rate|Dichte der Stützen|%
        support_line_distance|Linienabstand der Stützen|mm
        support_brim_enable|Brim für Stützen|
        support_brim_width|Breite des Stützen-Brims|mm
        support_z_distance|Abstand der Stützen senkrecht|mm
        support_top_distance|Abstand der Stützen oben|mm
        support_bottom_distance|Abstand der Stützen unten|mm
        support_xy_distance|Abstand der Stützen seitlich|mm
        support_xy_distance_overhang|Kleinster seitlicher Abstand der Stützen|mm
        support_join_distance|Stützen verbinden bis|mm
        support_offset|Stützen verbreitern um|mm
        minimum_support_area|Kleinste Stützfläche|mm²
        support_interface_enable|Trennschicht an Stützen|
        support_roof_enable|Trennschicht oben auf Stützen|
        support_bottom_enable|Trennschicht unter Stützen|
        support_interface_height|Dicke der Trennschicht|mm
        support_interface_density|Dichte der Trennschicht|%
        support_interface_pattern|Muster der Trennschicht|
        support_tree_angle|Größter Astwinkel der Baumstützen|°
        support_tree_branch_diameter|Astdicke der Baumstützen|mm
        support_tree_tip_diameter|Astspitzen der Baumstützen|mm
        support_use_towers|Türme als Stütze für kleine Stellen|
        adhesion_type|Haftung|
        skirt_line_count|Skirt-Linien|
        skirt_gap|Abstand des Skirts|mm
        skirt_brim_minimal_length|Skirt und Brim mindestens|mm
        brim_width|Brim-Breite|mm
        brim_line_count|Brim-Linien|
        brim_gap|Abstand des Brims|mm
        brim_location|Lage des Brims|
        brim_replaces_support|Brim ersetzt Stützen|
        raft_margin|Überstand des Rafts|mm
        raft_airgap|Luftspalt über dem Raft|mm
        raft_surface_layers|Obere Raft-Schichten|
        layer_0_z_overlap|Erste Schicht in den Raft drücken|mm
        prime_blob_enable|Materialtropfen am Anfang|
        meshfix_union_all|Überlappende Teile vereinen|
        meshfix_union_all_remove_holes|Alle Löcher entfernen|
        meshfix_extensive_stitching|Offene Stellen im Modell schließen|
        meshfix_maximum_resolution|Feinste Auflösung|mm
        meshfix_maximum_deviation|Größte Abweichung|mm
        print_sequence|Druckreihenfolge|
        magic_mesh_surface_mode|Oberflächenmodus|
        magic_spiralize|Vasenmodus|
        smooth_spiralized_contours|Vasenmodus glätten|
        adaptive_layer_height_enabled|Anpassbare Schichthöhe|
        adaptive_layer_height_variation|Anpassbare Schichthöhe bis|mm
        magic_fuzzy_skin_enabled|Raue Außenhaut|
        magic_fuzzy_skin_thickness|Tiefe der rauen Außenhaut|mm
        conical_overhang_enabled|Überhänge druckbar machen|
        coasting_enable|Material am Bahnende auslaufen lassen|
        coasting_volume|Menge beim Auslaufen|mm³
        bridge_settings_enabled|Eigene Werte für Brücken|
        bridge_wall_speed|Tempo der Brückenwände|mm/s
        bridge_skin_speed|Tempo der Brücken|mm/s
        bridge_skin_material_flow|Materialfluss der Brücken|%
        bridge_fan_speed|Lüfter bei Brücken|%
        wall_overhang_angle|Überhang der Wand ab|°
        slicing_tolerance|Toleranz beim Schneiden|
        draft_shield_enabled|Windschutz drucken|
        ooze_shield_enabled|Tropfschutz drucken|
        relative_extrusion|Relative Extrusion|
        """;

    /// <summary>Auswahlwerte. Mit „Einstellung=Wert“ für Werte, die je nach Einstellung etwas anderes heißen.</summary>
    private const string Werte = """
        True|an
        False|aus
        none|keine
        skirt|Skirt
        brim|Brim
        raft|Raft
        lines|Linien
        grid|Gitter
        triangles|Dreiecke
        trihexagon|Dreiecke und Sechsecke
        cubic|Würfel
        cubicsubdiv|Würfel, innen gröber
        tetrahedral|Oktett
        quarter_cubic|Viertelwürfel
        concentric|Konzentrisch
        zigzag|Zickzack
        cross|Kreuz
        cross_3d|3D-Kreuz
        gyroid|Gyroid
        lightning|Blitz
        honeycomb|Waben
        octagon|Achtecke
        normal|normal
        tree|Baum
        buildplate|nur auf dem Bett
        everywhere|überall
        inside_out|von innen nach außen
        outside_in|von außen nach innen
        z_seam_type=back|an fester Stelle
        shortest|kürzester Weg
        random|zufällig
        sharpest_corner|schärfste Kante
        backleft|hinten links
        back|hinten
        backright|hinten rechts
        right|rechts
        frontright|vorn rechts
        front|vorn
        frontleft|vorn links
        left|links
        middle|Mitte
        z_seam_corner_none|egal
        z_seam_corner_inner|verbergen
        z_seam_corner_outer|zeigen
        z_seam_corner_any|verbergen oder zeigen
        z_seam_corner_weighted|geschickt verbergen
        off|aus
        retraction_combing=all|überall
        noskin|nicht in Ober- und Unterseite
        no_outer_surfaces|nicht auf Außenflächen
        retraction_combing=infill|nur in der Füllung
        automatic|automatisch
        force_retracted|immer
        force_not_retracted|nie
        print_sequence=all_at_once|alle Teile zugleich
        one_at_a_time|ein Teil nach dem anderen
        brim_location=outside|nur außen
        brim_location=inside|nur innen
        brim_location=everywhere|überall
        magic_mesh_surface_mode=surface|nur Oberfläche
        magic_mesh_surface_mode=both|beides
        slicing_tolerance=middle|Mitte
        exclusive|nur innerhalb des Modells
        inclusive|Modell ganz enthalten
        """;

    private static readonly Dictionary<string, (string Name, string Einheit)> Namen =
        Zeilen(Tabelle).ToDictionary(t => t[0], t => (t[1], t[2]));
    private static readonly Dictionary<string, string> Worte = Zeilen(Werte).ToDictionary(t => t[0], t => t[1]);

    private static IEnumerable<string[]> Zeilen(string s) => s.ReplaceLineEndings("\n").Split('\n').Select(z => z.Split('|'));

    public static IReadOnlyCollection<string> Bekannt => Namen.Keys;

    /// <summary>Lesbare Zeile. Selten gebrauchte Einstellungen ohne eigenen Namen behalten Curas Bezeichnung.</summary>
    public static string Zeile(string name, string wert)
    {
        if (!Namen.TryGetValue(name, out var n)) return $"Cura {name}: {wert}";
        if (Worte.TryGetValue($"{name}={wert}", out var wort) || Worte.TryGetValue(wert, out wort)) return $"{n.Name}: {wort}";
        if (!double.TryParse(wert, NumberStyles.Float, CultureInfo.InvariantCulture, out var z)) return $"{n.Name}: {wert}";
        return $"{n.Name}: {z.ToString("0.####", CultureInfo.GetCultureInfo("de-DE"))} {n.Einheit}".TrimEnd();
    }

    /// <summary>Übersetzt Zeilen, die 0.8.0 noch mit Curas Namen ins Tagebuch geschrieben hat. Andere bleiben, wie sie sind.</summary>
    public static string Lesbar(string zeile)
    {
        int trenner = zeile.IndexOf(": ", StringComparison.Ordinal);
        return zeile.StartsWith("Cura ", StringComparison.Ordinal) && trenner > 5 ? Zeile(zeile[5..trenner], zeile[(trenner + 2)..]) : zeile;
    }
}
