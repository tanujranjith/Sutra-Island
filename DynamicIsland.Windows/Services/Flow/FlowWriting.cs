using System.Text.RegularExpressions;
using DynamicIsland.Windows.Models;
namespace DynamicIsland.Windows.Services.Flow;

internal static partial class FlowWriting
{
    static bool Matches(string name,string? app) => string.Equals(Path.GetFileNameWithoutExtension(name),app,StringComparison.OrdinalIgnoreCase)
        || string.Equals(name,app,StringComparison.OrdinalIgnoreCase);
    internal static bool Excluded(AppSettings s,string? app) => string.IsNullOrEmpty(app) ||
        (s.FlowExcluded ?? "").Split([',','\n',';'],StringSplitOptions.TrimEntries).Any(a=>Matches(a,app));
    internal static IReadOnlyList<string> Terms(AppSettings s,string? app) =>
        Pairs(s.FlowAppTerms).Where(p=>Matches(p.Key,app)).SelectMany(p=>p.Value.Split(',',StringSplitOptions.TrimEntries))
        .Concat((s.FlowLearned ?? "").Split(',',StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(term=>s.FlowVocabulary.Contains(term,StringComparer.OrdinalIgnoreCase))
            .OrderByDescending(term=>s.FlowCorrectionCounts.GetValueOrDefault(term)))
        .Concat(s.FlowVocabulary.ToArray()).Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Take(300).ToArray();

    internal static string Profile(AppSettings s,string? app,string title)
    {
        var name=app?.ToLowerInvariant();
        if (Terminal(app)) return "Terminal";
        var custom=Pairs(s.FlowProfiles).FirstOrDefault(p=>Matches(p.Key,app)).Value ?? s.FlowProfile;
        if (!string.IsNullOrEmpty(custom) && custom!="Automatic") return new[]{"Messages","Email","Documents","Notes","Prompts","General","Terminal","Code"}.FirstOrDefault(p=>p.Equals(custom,StringComparison.OrdinalIgnoreCase))??"General";
        if (FlowCodeText.IsCodeEditor(app)) return "Code";
        if (name is "chrome" or "msedge" or "firefox" or "brave" or "vivaldi" or "opera")
        {
            if (Regex.IsMatch(title,"Gmail|Outlook",RegexOptions.IgnoreCase)) return "Email";
            if (Regex.IsMatch(title,"Google Docs|Word Online",RegexOptions.IgnoreCase)) return "Documents";
            if (Regex.IsMatch(title,"ChatGPT|Claude|Gemini",RegexOptions.IgnoreCase)) return "Prompts";
            if (Regex.IsMatch(title,"Slack|Discord|WhatsApp|Messenger",RegexOptions.IgnoreCase)) return "Messages";
        }
        return name switch {
            "outlook" or "olk" or "thunderbird"=>"Email", "winword" or "libreoffice"=>"Documents",
            "discord" or "slack" or "ms-teams" or "telegram" or "whatsapp"=>"Messages",
            "chatgpt" or "claude"=>"Prompts", "notion" or "onenote" or "sutra" or "island" or "dynamicisland.windows"=>"Notes", _=>"General"};
    }
    internal static string Finish(AppSettings s,string text,string profile)
    {
        if(s.FlowCleanup!=FlowCleanupMode.Off && s.FlowSmartFormatting){
            if(profile=="Messages" && text.Count(c=>c=='.')==1 && text.Length<100) text=text.TrimEnd('.');
            if(profile=="Email") text=Regex.Replace(text,@"(?i)^((?:hi|hello|dear) [\p{L}]+,)\s+","$1\n\n");
            if(profile=="Notes") text=Regex.Replace(text,@"(?i)(^|\s)next item[,.]?\s+","\n• ").Trim();
            if(Regex.IsMatch(text,@"(?i)^first\b.+[.!?]\s+second\b"))
                foreach(var (marker,n) in new[]{("first",1),("second",2),("third",3),("fourth",4),("fifth",5)})
                    text=Regex.Replace(text,$@"(?i)(^|(?<=[.!?])\s+){marker},?\s+",(n==1?"":"\n")+n+". ");
        }
        foreach(var p in Pairs(s.FlowReplacements).OrderByDescending(p=>p.Key.Length))
            text=Regex.Replace(text,@"(?i)(?<!\w)"+Regex.Escape(p.Key)+@"(?!\w)",_=>p.Value);
        return text;
    }
}
