namespace OppressiveCombatUI.Modules.EncounterIntro;

internal static class Thai
{
    // v0.115.0 silently falls back to English for these keys. Prefer any actual translation.
    internal static string Fill(string key, string value)
    {
        if (value.Any(c => c > 127)) return value;
        return key switch
        {
            "AEONGLASS_BOSS" => "นาฬิกาทรายนิรันดร์",
            "BYGONE_EFFIGY_ELITE" => "รูปปั้นโบราณ",
            "CEREMONIAL_BEAST_BOSS" => "อสูรพิธีกรรม",
            "DECIMILLIPEDE_ELITE" => "กิ้งกือพิฆาต",
            "ENTOMANCER_ELITE" => "จอมเวทแมลง",
            "INFESTED_PRISMS_ELITE" => "ปริซึมติดเชื้อ",
            "KAISER_CRAB_BOSS" => "ปูจักรพรรดิ",
            "KNIGHTS_ELITE" => "แก๊งอัศวิน",
            "MECHA_KNIGHT_ELITE" => "อัศวินจักรกล",
            "PHANTASMAL_GARDENERS_ELITE" => "คนสวนภูตผี",
            "QUEEN_BOSS" => "ราชินี",
            "SKULKING_COLONY_ELITE" => "ฝูงปะการังซุ่มซ่อน",
            "SOUL_NEXUS_ELITE" => "ศูนย์รวมวิญญาณ",
            "TERROR_EEL_ELITE" => "ปลาไหลสยองขวัญ",
            "THE_INSATIABLE_BOSS" => "ผู้หิวโหยไม่รู้จักอิ่ม",
            "THE_KIN_BOSS" => "เหล่าเครือญาติ",
            "VANTOM_BOSS" => "แวนทอม",
            "BYGONE_EFFIGY.moves.SLEEP.speakLine1" => "การเดินทางของเจ้าสิ้นสุดที่นี่...",
            "FLAIL_KNIGHT.name" => "อัศวินลูกตุ้ม",
            "SPECTRAL_KNIGHT.name" => "อัศวินภูตผี",
            "MAGI_KNIGHT.name" => "อัศวินเวทมนตร์",
            "CRUSHER.name" => "ก้ามบดขยี้",
            "KIN_FOLLOWER.name" => "สาวกเครือญาติ",
            "KIN_PRIEST.name" => "นักบวชเครือญาติ",
            "ROCKET.name" => "จรวด",
            "TORCH_HEAD_AMALGAM.name" => "ร่างรวมอสูรหัวคบเพลิง",
            _ => value
        };
    }
}
