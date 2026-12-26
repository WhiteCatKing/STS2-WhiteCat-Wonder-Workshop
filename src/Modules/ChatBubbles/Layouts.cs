namespace OppressiveCombatUI.Modules.ChatBubbles;

internal record Layout(string Id, string Name, string Send, string Space, string NewLine, string History,
    string Extra, params (string Id, string Name)[] Modes)
{
    internal const string Latin = "qwertyuiop/asdfghjkl/zxcvbnm";
    internal static readonly Layout[] All = [
        new("zhs","简体中文","发送","空格","换行","本局对话","，。！？、；：“”《》…",
            ("pin","拼音 26 键"),("nine","拼音九键"),("ink","手写"),("wubi","五笔 86"),("stroke","笔画"),("latin","英文")),
        new("zht","繁體中文","傳送","空格","換行","本局對話","，。！？、；：「」《》…",
            ("pin","拼音 26 鍵"),("nine","拼音九鍵"),("ink","手寫"),("wubi","五筆 86"),("stroke","筆畫"),("latin","英文")),
        new("eng","English","Send","Space","Return","Run chat","",("latin","QWERTY"),("dvorak","Dvorak"),("colemak","Colemak")),
        new("jpn","日本語","送信","空白","改行","チャット履歴","、。！？「」ーっゃゅょ",("hira","ひらがな"),("kata","カタカナ"),("latin","英数")),
        new("kor","한국어","전송","공백","줄 바꿈","대화 기록","",("hangul","두벌식"),("latin","영문")),
        new("deu","Deutsch","Senden","Leertaste","Umbruch","Chatverlauf","äöüß",("qwertz","QWERTZ"),("latin","QWERTY")),
        new("fra","Français","Envoyer","Espace","Retour","Discussion","éèàçùêëâîïôœ",("azerty","AZERTY"),("latin","QWERTY")),
        new("spa","Español","Enviar","Espacio","Retorno","Conversación","ñáéíóúü¿¡",("es","Español"),("latin","QWERTY")),
        new("ita","Italiano","Invia","Spazio","Invio","Conversazione","àèéìòù",("latin","QWERTY"),("qwertz","QWERTZ")),
        new("ptb","Português","Enviar","Espaço","Retorno","Conversa","çãáàâéêíóôõú",("br","ABNT2"),("latin","QWERTY")),
        new("rus","Русский","Послать","Пробел","Перенос","Чат забега","ёхъэжбю",("ru","ЙЦУКЕН"),("latin","Латиница")),
        new("pol","Polski","Wyślij","Spacja","Enter","Czat","ąćęłńóśźż",("latin","Programisty"),("qwertz","QWERTZ")),
        new("tur","Türkçe","Gönder","Boşluk","Satır","Sohbet","ğüşıöçİ",("tr","Türkçe Q"),("trf","Türkçe F")),
        new("ind","Indonesia","Kirim","Spasi","Baris","Obrolan","",("latin","QWERTY"),("dvorak","Dvorak")),
        new("tha","ไทย","ส่ง","เว้นวรรค","ขึ้นบรรทัด","แชต","ภถุึคตจขชฃๆไำพะ",("thai","เกษมณี"),("latin","อังกฤษ")),
        new("ara","العربية","إرسال","مسافة","سطر","المحادثة","ذجدطكظوزةىؤءئ",("ar","العربية"),("latin","لاتيني")),
        new("vie","Tiếng Việt","Gửi","Cách","Xuống dòng","Trò chuyện","ăâđêôơư",("telex","Telex"),("latin","QWERTY"))
    ];
    internal static Layout Get(string id) => All.FirstOrDefault(l => l.Id == (id switch { "esp" => "spa", "por" => "ptb", _ => id })) ?? All[2];
    internal static string Keys(string mode, bool shift) => mode switch
    {
        "qwertz" => "qwertzuiop/asdfghjkl/yxcvbnm",
        "azerty" => "azertyuiop/qsdfghjklm/wxcvbn",
        "es" => "qwertyuiop/asdfghjklñ/zxcvbnm",
        "br" => "qwertyuiop/asdfghjklç/zxcvbnm",
        "tr" => "qwertyuıopğü/asdfghjklşi/zxcvbnmöç",
        "trf" => "fgğıodrnhpqw/uieaütkmlyşx/jövcçzsb",
        "dvorak" => "',.pyfgcrl/aoeuidhtns/;qjkxbm",
        "colemak" => "qwfpgjluy;/arstdhneio/zxcvbkm",
        "ru" => "йцукенгшщзхъ/фывапролджэ/ячсмитьбю",
        "ar" => "ضصثقفغعهخحجد/شسيبلاتنمكط/ئءؤرلىةوزظ",
        "thai" => shift ? "๐ฎฑธํ๊ณฯญฐ/ฤฆฏโฌ็๋ษศซ/()ฉฮฺ์?ฒฬฦ" : "ๆไำพะัีรนยบล/ฟหกดเ้่าสวง/ผปแอิืทมใฝ",
        "hangul" => shift ? "ㅃㅉㄸㄲㅆㅛㅕㅑㅒㅖ/ㅁㄴㅇㄹㅎㅗㅓㅏㅣ/ㅋㅌㅊㅍㅠㅜㅡ" : "ㅂㅈㄷㄱㅅㅛㅕㅑㅐㅔ/ㅁㄴㅇㄹㅎㅗㅓㅏㅣ/ㅋㅌㅊㅍㅠㅜㅡ",
        _ => Latin
    };

    internal static string Physical(char physical, string mode, bool shift)
    {
        string[] rows = Keys(mode, shift).Split('/');
        string[] source = ["qwertyuiop[]", "asdfghjkl;'", "zxcvbnm,./"];
        for (int i = 0; i < 3; i++)
        {
            int j = source[i].IndexOf(physical);
            if (j >= 0 && j < rows[i].Length) return Case(rows[i][j].ToString(), mode, shift);
        }
        return "";
    }
    internal static string Case(string s, string mode, bool shift) =>
        !shift ? s : mode == "tr" && s == "i" ? "İ" : s.ToUpperInvariant();

    private static readonly Dictionary<string, string> Kana = new()
    {
        ["shi"] = "し",
        ["chi"] = "ち",
        ["tsu"] = "つ",
        ["fu"] = "ふ",
        ["ji"] = "じ",
        ["nn"] = "ん",
        ["n'"] = "ん",
        ["ya"] = "や",
        ["yu"] = "ゆ",
        ["yo"] = "よ",
        ["wa"] = "わ",
        ["wo"] = "を",
        ["xtu"] = "っ",
        ["ltu"] = "っ"
    };
    static Layout()
    {
        foreach (var row in new[]{" あいうえお","kかきくけこ","sさしすせそ","tたちつてと","nなにぬねの","hはひふへほ",
            "mまみむめも","rらりるれろ","gがぎぐげご","zざじずぜぞ","dだぢづでど","bばびぶべぼ","pぱぴぷぺぽ","xぁぃぅぇぉ"})
            for (int i = 0; i < 5; i++) Kana[(row[0].ToString().Trim() + "aiueo"[i])] = row[i + 1].ToString();
        foreach (var stem in new[] { "kyき", "syし", "shし", "chち", "tyち", "nyに", "hyひ", "myみ", "ryり", "gyぎ", "jじ", "byび", "pyぴ" })
            for (int i = 0; i < 3; i++) Kana[stem[..^1] + "auo"[i]] = stem[^1].ToString() + "ゃゅょ"[i];
    }
    internal static string Roman(string code, bool kata, bool final = false)
    {
        string output = "";
        for (int i = 0; i < code.Length;)
        {
            if (i + 1 < code.Length && code[i] == code[i + 1] && !"aeioun".Contains(code[i])) { output += "っ"; i++; continue; }
            int n = Math.Min(3, code.Length - i);
            while (n > 0 && !Kana.ContainsKey(code.Substring(i, n))) n--;
            if (n > 0) { output += Kana[code.Substring(i, n)]; i += n; }
            else if (code[i] == 'n' && (i + 1 < code.Length && code[i + 1] != 'y' || final)) { output += "ん"; i++; }
            else output += code[i++];
        }
        return kata ? new string(output.Select(c => c is >= 'ぁ' and <= 'ゖ' ? (char)(c + 96) : c).ToArray()) : output;
    }

    internal static string Korean(string keys)
    {
        const string start = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ", vowels = "ㅏㅐㅑㅒㅓㅔㅕㅖㅗㅘㅙㅚㅛㅜㅝㅞㅟㅠㅡㅢㅣ", end = " ㄱㄲㄳㄴㄵㄶㄷㄹㄺㄻㄼㄽㄾㄿㅀㅁㅂㅄㅅㅆㅇㅈㅊㅋㅌㅍㅎ";
        const string pairs = "ㅗㅏㅘㅗㅐㅙㅗㅣㅚㅜㅓㅝㅜㅔㅞㅜㅣㅟㅡㅣㅢㄱㅅㄳㄴㅈㄵㄴㅎㄶㄹㄱㄺㄹㅁㄻㄹㅂㄼㄹㅅㄽㄹㅌㄾㄹㅍㄿㄹㅎㅀㅂㅅㅄ";
        string result = "";
        for (int i = 0; i < keys.Length; i++)
        {
            int l = start.IndexOf(keys[i]);
            if (l < 0 || i + 1 == keys.Length || !vowels.Contains(keys[i + 1])) { result += keys[i]; continue; }
            int v = vowels.IndexOf(keys[++i]), t = 0;
            int pair = i + 1 < keys.Length ? pairs.IndexOf(keys.Substring(i, 2), StringComparison.Ordinal) : -1;
            if (pair >= 0 && pair % 3 == 0 && vowels.Contains(pairs[pair + 2])) { v = vowels.IndexOf(pairs[pair + 2]); i++; }
            if (i + 1 < keys.Length && end.Contains(keys[i + 1]) && (i + 2 >= keys.Length || !vowels.Contains(keys[i + 2])))
            {
                t = end.IndexOf(keys[++i]);
                pair = i + 1 < keys.Length ? pairs.IndexOf(keys.Substring(i, 2), StringComparison.Ordinal) : -1;
                if (pair >= 0 && pair % 3 == 0 && (i + 2 >= keys.Length || !vowels.Contains(keys[i + 2])))
                { t = end.IndexOf(pairs[pair + 2]); i++; }
            }
            result += (char)(0xac00 + (l * 21 + v) * 28 + t);
        }
        return result;
    }
}
