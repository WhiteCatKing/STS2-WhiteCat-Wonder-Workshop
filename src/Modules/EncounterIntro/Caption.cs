using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OppressiveCombatUI.Modules.EncounterIntro;

internal readonly record struct Caption(string Title, string Second = "")
{
    internal string ImageKey => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(Title + "\n" + Second)).AsSpan(0, 8));

    internal static bool Eligible(bool bossOrElite, bool rock) => bossOrElite || rock;

    internal static string Plain(string? text) =>
        Regex.Replace(text ?? "", @"\[/?[^\]\r\n]+\]", "").Replace('\n', ' ').Replace('\r', ' ').Trim();

    internal static Caption Resolve(string id, string name, bool rock, string language, Func<string,string> lookup)
    {
        var words = Words.For(language);
        if (rock) return new(words.Father, words.Anthony);
        if (language == "tha")
        {
            name = Thai.Fill(id, name);
            var source = lookup;
            lookup = key => Thai.Fill(key, source(key));
        }
        string Pair(string a, string b) => a + (language is "zhs" or "zht" or "jpn" ? "&" : " & ") + b;
        return id switch
        {
            "KNIGHTS_ELITE" => new(name, Pair(Pair(lookup("FLAIL_KNIGHT.name"), lookup("SPECTRAL_KNIGHT.name")),
                lookup("MAGI_KNIGHT.name"))),
            "CEREMONIAL_BEAST_BOSS" => new(name, words.Reminder),
            "PHROG_PARASITE_ELITE" => new(name, words.Mere),
            "TERROR_EEL_ELITE" => new(name, words.Hey),
            "THE_KIN_BOSS" => new(name, Pair(lookup("KIN_PRIEST.name"), lookup("KIN_FOLLOWER.name"))),
            "KAISER_CRAB_BOSS" => new(name, Pair(lookup("CRUSHER.name"), lookup("ROCKET.name"))),
            "BYGONE_EFFIGY_ELITE" => new(name, language == "zhs" ? "你的旅途到此为止了" :
                Plain(lookup("BYGONE_EFFIGY.moves.SLEEP.speakLine1"))),
            "PHANTASMAL_GARDENERS_ELITE" => new(name, words.Killer),
            "QUEEN_BOSS" => new(Pair(name, lookup("TORCH_HEAD_AMALGAM.name")), words.Lamp),
            "AEONGLASS_BOSS" => new(name, words.Type),
            "TEST_SUBJECT_BOSS" => new(name, words.Dog),
            _ => new(name)
        };
    }

    private record Words(string Killer, string Lamp, string Type, string Dog, string Father, string Anthony,
        string Reminder, string Mere, string Hey)
    {
        internal static Words For(string language) => language switch
        {
            "zhs" => new("联机杀手", "不许无视灯", "请输入文本", "哎？大狗！", "安父", "安东尼的父亲", "这倒提醒我了", "！？区区？！", "嗨 man？"),
            "zht" => new("連線殺手", "不許無視燈", "請輸入文字", "咦？大狗！", "安父", "安東尼的父親", "這倒提醒我了", "！？區區？！", "嗨 man？"),
            "jpn" => new("マルチプレイキラー", "灯りを無視するな", "テキストを入力してください", "えっ？でっかい犬！", "アンパパ", "アンソニーの父", "そういえば思い出した", "！？たかが？！", "よっ、マン？"),
            "kor" => new("멀티플레이 킬러", "등불을 무시하지 마", "텍스트를 입력하세요", "어? 큰 강아지다!", "안 아빠", "앤서니의 아버지", "그러고 보니 생각났어", "!? 고작?!", "어이, 친구?"),
            "deu" => new("Koop-Killer", "Ignorier die Lampe nicht!", "Text eingeben", "Huch? Ein großer Hund!", "Papa Ant", "Anthonys Vater", "Das erinnert mich an was", "!? Nur das?!", "Hey, Mann?"),
            "spa" or "esp" => new("El terror del cooperativo", "¡No ignores la lámpara!", "Introduce el texto", "¿Eh? ¡Un perro enorme!", "Papá Ant", "El padre de Anthony", "Eso me recuerda algo", "¿¡Solo eso!?", "¿Qué tal, tío?"),
            "fra" => new("Le fléau de la coop", "Ne néglige pas la lampe !", "Saisissez du texte", "Hein ? Un gros chien !", "Papa Ant", "Le père d’Anthony", "Ça me fait penser à un truc", "!? Rien que ça ?!", "Salut, mec ?"),
            "ind" => new("Pembunuh Mode Multipemain", "Jangan abaikan lampunya!", "Masukkan teks", "Eh? Anjing besar!", "Papa Ant", "Ayah Anthony", "Aku jadi ingat", "!? Cuma segitu?!", "Hai, bro?"),
            "ita" => new("Il terrore della co-op", "Non ignorare la lampada!", "Inserisci il testo", "Eh? Un cagnone!", "Papà Ant", "Il padre di Anthony", "Ora che ci penso", "!? Tutto qui?!", "Ehi, amico?"),
            "pol" => new("Pogromca kooperacji", "Nie ignoruj lampy!", "Wpisz tekst", "Co? Wielki pies!", "Tata Ant", "Ojciec Anthony’ego", "To mi przypomniało", "!? Tylko tyle?!", "Hej, stary?"),
            "ptb" => new("O terror do cooperativo", "Não ignore a lâmpada!", "Digite o texto", "Ué? Um cachorrão!", "Papai Ant", "O pai de Anthony", "Isso me lembrou uma coisa", "!? Só isso?!", "E aí, cara?"),
            "rus" => new("Убийца кооператива", "Не игнорируй лампу!", "Введите текст", "А? Огромный пёс!", "Папа Энт", "Отец Энтони", "А ведь это напомнило мне", "!? Всего-то?!", "Привет, чувак?"),
            "tha" => new("นักฆ่าโหมดร่วมมือ", "อย่าเมินตะเกียง!", "กรุณาป้อนข้อความ", "เอ๊ะ? หมาตัวโต!", "พ่อแอน", "พ่อของแอนโทนี", "นึกขึ้นได้พอดี", "!? แค่นี้เองเหรอ?!", "ไง เพื่อน?"),
            "tur" => new("Çok Oyunculu Mod Katili", "Lambayı görmezden gelme!", "Metin girin", "Ha? Kocaman köpek!", "Baba Ant", "Anthony’nin babası", "Bak, şimdi hatırladım", "!? Sadece bu mu?!", "Selam dostum?"),
            "ara" => new("قاتل اللعب الجماعي", "لا تتجاهل المصباح!", "أدخل النص", "ماذا؟ كلب ضخم!", "بابا أن", "والد أنتوني", "هذا يذكّرني بشيء", "!؟ هذا فقط؟!", "مرحبًا يا رجل؟"),
            _ => new("Co-op Killer", "Don’t ignore the lamp!", "Enter text here", "Huh? Big dog!", "Papa Ant", "Anthony’s father", "That reminds me", "!? A mere...?!", "Hey man?")
        };
    }
}
