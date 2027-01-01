using System.Text.RegularExpressions;

namespace EquityFlow;

public static partial class Lexicon
{
    // Match known error templates only. Retain codes, references, amounts and broker-supplied text.
    public static string Message(string text)
    {
        if(!text.Contains('\n'))return Line(text);
        return string.Join("\n",text.Split('\n').Select(Line));
    }

    private static string Line(string text)
    {
        if(Labels.TryGetValue(text,out var literal))return literal;
        int split=text.IndexOf(" — ",StringComparison.Ordinal);
        if(split>0 && Labels.TryGetValue(text[(split+3)..],out var error))
        {
            string[] prefix=text[..split].Split(' ',3);
            if(prefix.Length>=2 && Enum.TryParse<Kind>(prefix[1],out var kind))
                prefix[1]=Translate(kind.ToString());
            return string.Join(" ",prefix)+" — "+error;
        }
        const string missing=" has no usable price. Valuation is incomplete.";
        if(text.EndsWith(missing,StringComparison.Ordinal))
            return text[..^missing.Length]+" සඳහා වලංගු මිලක් නැත. තක්සේරුව අසම්පූර්ණයි.";
        const string stale=" uses a cached price from ";
        int mark=text.IndexOf(stale,StringComparison.Ordinal);
        if(mark>=0)return text[..mark]+" සඳහා "+text[(mark+stale.Length)..].TrimEnd('.')+" දින සුරැකි මිල යොදා ඇත.";
        if(text.Contains(": requested ",StringComparison.Ordinal))
        {
            var match=Regex.Match(text,@"^(.+): requested ([\d.]+), only ([\d.]+) available after open orders\.$");
            if(match.Success)return $"{match.Groups[1].Value} සඳහා ඉල්ලූ ප්‍රමාණය {match.Groups[2].Value} යි. පොරොත්තු ඇණවුම් වෙන් කළ පසු ඇත්තේ {match.Groups[3].Value} පමණි.";
        }
        return text;
    }

    static void AddValidationLabels(Dictionary<string,string> t)
    {
        t["Choose a unique nickname."]="වෙනත් ගිණුමකට භාවිත නොකළ කෙටි නමක් යොදන්න.";
        t["Choose a unique portfolio name."]="වෙනත් කළඹකට භාවිත නොකළ නමක් යොදන්න.";
        t["Choose a real portfolio first."]="පළමුව සැබෑ කළඹක් තෝරන්න.";
        t["Select at least one column."]="අවම වශයෙන් එක් තීරුවක් තෝරන්න.";
        t["Select at least one valid row."]="අවම වශයෙන් එක් වලංගු පේළියක් තෝරන්න.";
        t["Choose an existing ledger row or a matched record. Close this wizard to edit other transactions."]="දැනට ලෙජරයේ ඇති හෝ ගැළපෙන සටහනක් තෝරන්න. වෙනත් ගනුදෙනු වෙනස් කිරීමට මෙම කවුළුව වසන්න.";
        t["Choose ordered dates up to today, starting from 1900."]="1900 සිට අද දක්වා දින දෙකක් නිවැරදි අනුපිළිවෙළට තෝරන්න.";
        t["Choose a new file name. Existing Excel workbooks are protected from replacement."]="අලුත් ගොනු නමක් තෝරන්න. දැනට තිබෙන Excel වැඩපොත් වෙනුවට මෙම වාර්තාව සුරැකිය නොහැක.";
        t["Switch to a real portfolio to export."]="අපනයනය කිරීමට සැබෑ කළඹක් තෝරන්න.";
        t["Use a JSON file for the MoneyFlow export."]="MoneyFlow සඳහා JSON ගොනුවක් භාවිත කරන්න.";
        t["Enter an HTTPS endpoint."]="HTTPS ලිපිනයක් ඇතුළත් කරන්න.";
        t["The quote must be observed in the past."]="මිල නිරීක්ෂණය කළ වේලාව අනාගතයේ විය නොහැක.";
        t["Replace this price observation? Historical valuations may change."]="මෙම මිල වෙනස් කරන්නද? අතීත තක්සේරු වෙනස් විය හැක.";
        t["Feed unavailable. Previous quotes were retained."]="මිල දත්ත ලබාගත නොහැක. පෙර මිල සුරැකිව ඇත.";
        t["Check target date and positive amount."]="ඉලක්ක දිනය සහ ශුන්‍යයට වැඩි ඉලක්ක මුදලක් යොදා ඇත්දැයි පරීක්ෂා කරන්න.";
        t["Already on this list."]="මෙම ලැයිස්තුවේ දැනටමත් ඇත.";
        t["Enter a security for this rule."]="මෙම නීතිය සඳහා සුරැකුම් කේතයක් ඇතුළත් කරන්න.";
        t["Use a non-negative threshold."]="සීමාව සඳහා ශුන්‍යය හෝ ඊට වැඩි අගයක් යොදන්න.";
        t["Supply the ex date or record date."]="හිමිකම රහිත දිනය හෝ හිමිකම සටහන් කරන දිනය ඇතුළත් කරන්න.";
        t["Add an effective fee schedule in Broker accounts first."]="පළමුව තැරැව් ගිණුම් යටතේ අදාළ දිනයට වලංගු ගාස්තු වගුවක් යොදන්න.";
        t["Check the event year."]="සිදුවීමට අදාළ වසර පරීක්ෂා කරන්න.";
        t["Use a pending or expected status for a future event."]="අනාගත සිදුවීමක් සඳහා පොරොත්තු හෝ අපේක්ෂිත තත්ත්වය තෝරන්න.";
        t["Invalid lot quantity or cost."]="කොටස් කාණ්ඩයේ ප්‍රමාණය හෝ පිරිවැය වලංගු නැත.";
        t["The adjustment must leave shares and a nonnegative basis."]="ගැළපීමෙන් පසු කොටස් ඉතිරි විය යුතු අතර පිරිවැය ඍණ විය නොහැක.";
        t["Adjustment exceeds ledger precision."]="මෙම වෙනස ගණනය කිරීමට ලෙජරයේ දශම නිරවද්‍යතාව ප්‍රමාණවත් නොවේ.";
        t["Review and explicitly confirm the corporate action."]="සමාගම් ක්‍රියාමාර්ගය පරීක්ෂා කර තහවුරු කරන්න.";
        t["Eligible quantity cannot be negative."]="හිමිකම් ඇති ප්‍රමාණය ඍණ විය නොහැක.";
        t["Reconcile any open orders in the original units first."]="පළමුව පොරොත්තු ඇණවුම් මුල් ඒකක අනුව සසඳා නිවැරදි කරන්න.";
        t["Use new shares divided by old shares. Splits require a ratio above one and consolidations below one."]="නව කොටස් ගණන පැරණි කොටස් ගණනින් බෙදන්න. බෙදීමේදී අනුපාතය 1ට වැඩි විය යුතු අතර ඒකාබද්ධ කිරීමේදී 1ට අඩු විය යුතුය.";
        t["Enter the exact new shares granted."]="ලැබුණු නිවැරදි නව කොටස් ගණන ඇතුළත් කරන්න.";
        t["Use subscribed quantity and price. The cash payment is calculated automatically."]="මිලදී ගත් හිමිකම් කොටස් ගණන සහ මිල යොදන්න. ගෙවීම ස්වයංක්‍රීයව ගණනය වේ.";
        t["Enter a different successor code."]="වෙනත් නව සුරැකුම් කේතයක් ඇතුළත් කරන්න.";
        t["Check the successor exchange ratio."]="නව කොටස්වලට මාරු කිරීමේ අනුපාතය පරීක්ෂා කරන්න.";
        t["A name change has no cash impact."]="නම වෙනස් කිරීමෙන් මුදල් ශේෂය වෙනස් නොවේ.";
        t["Unsupported corporate action."]="මෙම සමාගම් ක්‍රියාමාර්ගයට සහාය නොදක්වයි.";
        t["Rates must be from 0 to under 100% and charges cannot be negative."]="අනුපාත 0 සිට 100%ට අඩු අගයක් විය යුතු අතර ගාස්තු ඍණ විය නොහැක.";
        t["Set a day-trade rate first."]="පළමුව දින ගනුදෙනු ගාස්තු අනුපාතය තෝරන්න.";
        t["The selling quantity must be within the holding."]="විකුණන කොටස් ගණන සතු කොටස් ගණන ඉක්මවිය නොහැක.";
        t["Choose a record type, state and date."]="සටහන් වර්ගය, තත්ත්වය සහ දිනය තෝරන්න.";
        t["Check order, execution and settlement dates."]="ඇණවුම් කළ දිනය, ගනුදෙනුව සිදු වූ දිනය සහ පියවීමේ දිනය පරීක්ෂා කරන්න.";
        t["Fees and withholding cannot be negative."]="ගාස්තු හා රඳවා ගැනීමේ බදු ඍණ විය නොහැක.";
        t["Choose a different destination account."]="ලැබෙන ගිණුම ලෙස වෙනත් ගිණුමක් තෝරන්න.";
        t["Confirm the transfer or save it as a draft."]="මාරුව තහවුරු කරන්න හෝ කෙටුම්පතක් ලෙස සුරකින්න.";
        t["Opening shares need a positive quantity and nonnegative cost basis."]="ආරම්භක කොටස් ගණන ශුන්‍යයට වැඩි විය යුතු අතර පිරිවැය ඍණ විය නොහැක.";
        t["Complete the cash entry or save it as a draft."]="මුදල් සටහන සම්පූර්ණ කරන්න හෝ කෙටුම්පතක් ලෙස සුරකින්න.";
        t["Enter a positive amount. Use the transaction type for the direction."]="ශුන්‍යයට වැඩි මුදලක් ඇතුළත් කරන්න. ලැබීම හෝ ගෙවීම ගනුදෙනු වර්ගය මගින් දක්වන්න.";
        t["Check gross dividend, withholding and eligibility."]="දළ ලාභාංශය, රඳවා ගැනීමේ බද්ද හා හිමිකම පරීක්ෂා කරන්න.";
        t["Use received or partially received to record a payment."]="ගෙවීමක් සටහන් කිරීමට ලැබුණු හෝ අර්ධ වශයෙන් ලැබුණු තත්ත්වය තෝරන්න.";
        t["Choose a dividend payment state."]="ලාභාංශ ගෙවීමේ තත්ත්වය තෝරන්න.";
        t["Received must match the net amount. Use a partial receipt for a smaller payment."]="ලද මුදල ශුද්ධ අගයට සමාන විය යුතුය. අඩු මුදලකට අර්ධ වශයෙන් ලැබුණු තත්ත්වය තෝරන්න.";
        t["Enter a security, positive quantity and price."]="සුරැකුම් කේතය හා ශුන්‍යයට වැඩි ප්‍රමාණයක් සහ මිලක් ඇතුළත් කරන්න.";
        t["An open order cannot be a fill."]="පොරොත්තු ඇණවුමක් සිදු කළ ගනුදෙනුවක් ලෙස යෙදිය නොහැක.";
        t["Open order exceeds available shares."]="පොරොත්තු ඇණවුමේ ප්‍රමාණය විකිණිය හැකි කොටස් ගණන ඉක්මවයි.";
        t["Select a valid order status."]="වලංගු ඇණවුම් තත්ත්වයක් තෝරන්න.";
        t["The source order or dividend must already exist in the same account."]="මුල් ඇණවුම හෝ ලාභාංශය එම ගිණුමේම කලින් සටහන් කර තිබිය යුතුය.";
        t["Reinvestments require a received dividend and a purchase."]="නැවත ආයෝජනයක් සඳහා ලැබුණු ලාභාංශයක් හා මිලදී ගැනීමක් අවශ්‍යයි.";
        t["Fill must match its parent order. Never book the order as another execution."]="සිදු කළ ගනුදෙනුව මුල් ඇණවුමට ගැළපිය යුතුය. ඇණවුම වෙනම ගනුදෙනුවක් ලෙස යළි ඇතුළත් නොකරන්න.";
        t["Executions exceed the order quantity."]="ගනුදෙනු ප්‍රමාණය ඇණවුමේ ප්‍රමාණය ඉක්මවයි.";
        t["Start date must not be after end date."]="ආරම්භක දිනය අවසන් දිනයට පසු විය නොහැක.";
        t["Unknown cost method."]="පිරිවැය ගණනය කිරීමේ ක්‍රමය හඳුනාගත නොහැක.";
        t["Fee schedules require a broker account and effective date."]="ගාස්තු වගුවට තැරැව් ගිණුමක් හා බලපැවැත්වෙන දිනයක් අවශ්‍යයි.";
        t["Only one fee schedule can start per broker account per date."]="එක් තැරැව් ගිණුමකට එක් දිනක ආරම්භ කළ හැක්කේ එක් ගාස්තු වගුවක් පමණි.";
        t["Check the quote's code, date, source, positive price and trading range."]="මිල සටහනේ කේතය, දිනය, මූලාශ්‍රය, ශුන්‍යයට වැඩි මිල හා මිල පරාසය පරීක්ෂා කරන්න.";
        t["Select a valid portfolio and broker account."]="වලංගු ආයෝජන කළඹක් හා තැරැව් ගිණුමක් තෝරන්න.";
        t["Duplicate or missing record ID."]="සටහන් අංකය නැත හෝ දැනටමත් භාවිතයේ ඇත.";
        t["Duplicate imported record."]="මෙම සටහන දැනටමත් ආනයනය කර ඇත.";
        t["Select a valid destination."]="වලංගු ගමනාන්තයක් තෝරන්න.";
        t["Duplicate entry."]="එකම සටහන දෙවරක් ඇතුළත් කර ඇත.";
        t["A security code is required."]="සුරැකුම් කේතයක් අවශ්‍යයි.";
        t["Buying power is negative. Check settlements, funding and pending orders."]="මිලදී ගැනීමේ හැකියාව ඍණයි. පියවීම්, තැන්පතු හා පොරොත්තු ඇණවුම් පරීක්ෂා කරන්න.";
    }
}
