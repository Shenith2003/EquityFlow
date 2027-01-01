using System.Text.Json;
using System.Windows.Automation;

namespace EquityFlow;

public partial class Shell
{
    const string AssistantSecret = "assistant.provider.v1";
    sealed record ProviderSettings(string Address, string Model, string Key);
    ProviderSettings? Provider()
    {
        string json = vm.Store.GetSecret(AssistantSecret);
        return json == "" ? null : JsonSerializer.Deserialize<ProviderSettings>(json);
    }

    void AssistantSettings()
    {
        var old = Provider();
        var form = new Form(this,L("Optional AI provider","AI සැපයුම්කරු"),600,710);
        form.Note(L("Use a provider or local model accepting Chat Completions requests. Enter the exact URL from your provider. EquityFlow asks before every request.",
            "Chat Completions භාවිත කරන සේවාවක් හෝ දේශීය ආකෘතියක් තෝරන්න. එක් එක් ඉල්ලීමට පෙර ඔබගේ අවසරය විමසයි."));
        var url = form.Text(L("Full HTTPS URL or local loopback URL", "සම්පූර්ණ URL ලිපිනය"),old?.Address);
        var model = form.Text(L("Model identifier","ආකෘතියේ නම"),old?.Model);
        var key = form.Secret(L("API key if required", "අවශ්‍ය නම් API යතුර"));
        var keep = new CheckBox
        {
            Content=L("Keep existing key for this exact endpoint", "මෙම ලිපිනය සඳහා පවතින යතුර තබන්න"),
            IsChecked = old?.Key.Length > 0, Foreground = B("Ink")
        };
        if (old?.Key.Length > 0) form.Add(keep);
        form.Note(L("The configuration and API key are protected by this Windows profile. They stay out of database backups. Local summaries work without any provider.",
            "සැකසුම් සහ API යතුර Windows ගිණුමෙන් සුරකින අතර උපස්ථවලට ඇතුළත් නොවේ. දේශීය සාරාංශ සඳහා සේවාවක් අවශ්‍ය නැත."));
        ProviderSettings Candidate()
        {
            string endpoint = AssistantClient.Address(url.Text.Trim()).AbsoluteUri;
            var name = model.Text.Trim();
            if (name.Length == 0) throw new ArgumentException(L("Enter the model name.", "ආකෘතියේ නම ඇතුළත් කරන්න."));
            string secret = key.Password.Trim();
            if (keep.IsChecked == true && secret == "" && old != null)
            {
                if (old.Address != endpoint) throw new ArgumentException(L("Enter a new key or clear the option to keep the old key.","නව යතුරක් ඇතුළත් කරන්න හෝ පෙර යතුර තබා ගැනීම අක්‍රීය කරන්න."));
                secret = old.Key;
            }
            return new ProviderSettings(endpoint,name,secret);
        }
        form.Add(Bar(Btn(L("Find local Ollama models","දේශීය Ollama ආකෘති සොයන්න"),()=>
        {
            if(!Yes(L("Query only Ollama on 127.0.0.1:11434 for installed model names? No API key or portfolio data is sent. The app will not download or launch a model.",
                "ස්ථාපිත ආකෘති නම් සඳහා 127.0.0.1:11434 හි Ollama වෙතින් විමසන්නද? යතුරක් හෝ කළඹ දත්ත නොයවයි. ආකෘති බාගත කිරීමක් හෝ ආරම්භ කිරීමක් සිදු නොවේ.")))return;
            var wait = new Form(form,L("Checking local models","දේශීය ආකෘති පරීක්ෂාව"),440,220);
            wait.Add(new ProgressBar{IsIndeterminate=true,Height=4});
            string[]? found=null;
            using var stop=new CancellationTokenSource();
            wait.Closed+=(_,_)=>stop.Cancel();
            wait.Loaded+=async (_,_)=>{
                try
                {
                    var available=await AssistantClient.LocalModelsAsync(new Uri(AssistantClient.OllamaEndpoint),stop.Token);
                    if(wait.IsVisible&&!SessionLocked)found=available;
                }
                catch(Exception)
                {
                    if(wait.IsVisible&&!SessionLocked)Error(L("Ollama is unavailable. Start the local server and try again.",
                        "Ollama සේවාව නොමැත. දේශීය සේවාව ආරම්භ කර නැවත උත්සාහ කරන්න."));
                }
                finally{if(wait.IsVisible)wait.Close();}
            };
            wait.Run();
            if(found==null)return;
            if(found.Length==0){Info(L("No local models are installed. Local portfolio summaries remain available without a model.",
                "දේශීය ආකෘති ස්ථාපනය කර නැත. ආකෘතියක් නොමැතිවද කළඹ සාරාංශ ලබා ගත හැක."));return;}
            var choose=new Form(form,L("Select a local model","දේශීය ආකෘතියක් තෝරන්න"),480,344);
            choose.Note(L("Check that this model runs entirely on your computer. Selecting it clears the API key in this form. Save to keep your choice.",
                "ආකෘතිය ඔබේ පරිගණකයේ පමණක් ක්‍රියා කරන බව තහවුරු කරන්න. තේරීමෙන් මෙම පෝරමයේ API යතුර ඉවත් වේ. තේරීම සුරකින්න."));
            var choice=choose.Choice(L("Model","ආකෘතිය"),found);
            if(!choose.Run(()=>true,L("Use model","ආකෘතිය භාවිත කරන්න")))return;
            url.Text=AssistantClient.OllamaEndpoint;model.Text=(string)choice.SelectedItem;
            key.Clear();keep.IsChecked=false;
        }),Btn(L("Test connection","සම්බන්ධතාවය පරීක්ෂා කරන්න"),()=>
        {
            string? reply=ReviewedRequest(Candidate(),AssistantClient.CheckInstructions,AssistantClient.CheckMessage,form,true);
            if(reply!=null)Info(reply.Equals("READY",StringComparison.OrdinalIgnoreCase)
                ? L("The provider returned READY. Save to keep this configuration.","සේවාව READY ලෙස පිළිතුරු දුන්නේය. සැකසුම් සුරකින්න.")
                : L("The server returned text but did not follow the test prompt. Verify the selected model.","සේවාවෙන් පිළිතුරක් ලැබුණද පරීක්ෂණ උපදෙස අනුගමනය කර නොමැත. ආකෘතිය පරීක්ෂා කරන්න."));
        })));
        form.Note(L("The test uses a fixed sample message. It requires review and may incur a provider charge.",
            "පරීක්ෂණය සඳහා භාවිත වන්නේ ආදර්ශ පණිවිඩයකි. ඔබගේ අවසරය අවශ්‍ය වන අතර ගාස්තු අය විය හැක."));
        if (old != null) form.Footer.Children.Add(Btn(L("Disconnect","විසන්ධි කරන්න"),() =>
        {
            if (!Yes(L("Remove the provider and stored key?", "සේවාව හා සුරැකි යතුර ඉවත් කරන්නේද?"))) return;
            vm.Store.SetSecret(AssistantSecret,"");
            form.DialogResult=true;
        }));
        if (form.Run(() =>
        {
            vm.Store.SetSecret(AssistantSecret, JsonSerializer.Serialize(Candidate()));
            return true;
        },L("Save","සුරකින්න"))) Render();
    }

    FrameworkElement AssistantPage()
    {
        var provider = Provider();
        var question = AssistantBox(L("Question","ප්‍රශ්නය"),75,false);
        var output = AssistantBox(L("Conversation","සංවාදය"),235,true);
        var document = AssistantBox(L("Document text","ලේඛන පෙළ"),180,false);
        var include = new CheckBox { Content=L("Add current portfolio summary and holdings", "වත්මන් කළඹ සාරාංශය සහ කොටස් එක් කරන්න"), Foreground=B("Ink") };
        var history = new CheckBox { Content=L("Include this page’s conversation", "මෙම පිටුවේ සංවාදය ඇතුළත් කරන්න"), Foreground=B("Ink") };
        var source = Txt(L("Paste an excerpt or open a document locally.","පෙළක් ඇතුළත් කරන්න හෝ ලේඛනයක් විවෘත කරන්න."),12,"Soft");
        void Add(string label,string answer)
        {
            output.AppendText((output.Text.Length == 0 ? "" : "\n\n") + label + "\n" + answer);
            output.ScrollToEnd();
        }
        void Offline(string query)
        {
            var answer = LocalAssistant.Answer(snap,vm.Currency,vm.Paper,query,vm.IsSi || LocalAssistant.IsSinhala(query));
            Add(L("Local","දේශීය") + "    ·    " + query,answer);
        }
        var prompts = Bar();
        foreach (var title in new[] {L("Overview","සාරාංශය"),L("Buying power","මුදල්"),L("Dividends","ලාභාංශ"),
            L("Concentration","බර"),L("Price checks","මිල පරීක්ෂා"),L("Monthly activity","මාසික ගනුදෙනු")})
            prompts.Children.Add(Btn(title,() => Offline(title)));
        void Ask(bool extraction)
        {
            if (provider == null) { AssistantSettings(); return; }
            string query = question.Text.Trim();
            if (query.Length == 0 && !extraction)
                throw new ArgumentException(L("Enter a question.", "ප්‍රශ්නයක් ඇතුළත් කරන්න."));
            if (extraction && string.IsNullOrWhiteSpace(document.Text))
                throw new ArgumentException(L("Open a document or paste the text to extract.", "ලේඛනයක් හෝ පෙළක් ඇතුළත් කරන්න."));
            string prompt = extraction ? "Extract completed records from this document." : query;
            if (!extraction && include.IsChecked == true)
                prompt += "\n\nCurrent scope\n" + LocalAssistant.Answer(snap,vm.Currency,vm.Paper,"overview",false) +
                    "\n" + LocalAssistant.Answer(snap,vm.Currency,vm.Paper,"holdings",false);
            if (!extraction && history.IsChecked == true && output.Text != "")
                prompt += "\n\nPrevious conversation\n" + output.Text;
            if (document.Text.Trim().Length > 0) prompt += "\n\nDocument text\n" + document.Text;
            string rules = AssistantClient.Instructions(extraction,vm.IsSi || LocalAssistant.IsSinhala(query));
            string? reply = ReviewedRequest(provider, rules, prompt);
            if (reply == null) return;
            if (extraction)
            {
                ReviewCandidate(reply,document.Text,true);
                return;
            }
            Add(L("AI draft · verify figures","AI පිළිතුර · අගයන් පරීක්ෂා කරන්න") + "    ·    " + query,reply);
            question.Clear();
        }
        var buttons = Bar(Btn(L("Answer locally","දේශීය පිළිතුර"),() =>
        {
            Offline(question.Text.Trim());
            question.Clear();
        },true));
        if (provider != null) buttons.Children.Add(Btn(L("Review AI request","AI ඉල්ලීම බලන්න"),() => Ask(false)));
        buttons.Children.Add(Btn(L("Clear chat","සංවාදය මකන්න"),output.Clear));
        var chat = Col(H(L("Portfolio questions","කළඹ පිළිබඳ ප්‍රශ්න")),
            Txt(L("Local answers use recorded balances. Choose a topic or ask in English or Sinhala. Other questions show the overview.",
                "දේශීය පිළිතුරු සටහන් කළ ශේෂ මත පදනම් වේ. මාතෘකාවක් තෝරන්න හෝ සිංහලෙන් හෝ ඉංග්‍රීසියෙන් අසන්න."),12,"Soft").Gap(bottom:10),
            prompts,output.Gap(0,6,0,12),Txt(L("Question","ප්‍රශ්නය"),12,"Soft",true).Gap(bottom:4),question.Gap(bottom:10));
        if (provider != null)
        {
            chat.Children.Add(include.Gap(bottom:7));
            chat.Children.Add(history.Gap(bottom:12));
        }
        chat.Children.Add(buttons);
        var docs = Col(H(L("Document review","ලේඛන පරීක්ෂාව")),source.Gap(bottom:9),
            Bar(Btn(L("Open file","ගොනුව විවෘත කරන්න"),() =>
            {
                string? file = OpenFile("Text, PDF or image|*.txt;*.csv;*.tsv;*.pdf;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff");
                if (file == null) return;
                var read = BackgroundRead(file);
                if (read == null) return;
                document.Text = read;
                source.Text = Path.GetFileName(file);
            }),Btn(L("Clear","ඉවත් කරන්න"),() => { source.Text = ""; document.Clear(); })),
            document.Gap(0,5,0,12),Txt(L("Remove identifiers and unrelated pages before a request. AI drafts can contain errors. Verify each amount, date and fee against the source.",
                "ඉල්ලීමට පෙර හඳුනාගැනීමේ දත්ත ඉවත් කරන්න. AI දෝෂ ඇති විය හැක. මුදල්, දිනය සහ ගාස්තු මුල් ලේඛනයෙන් පරීක්ෂා කරන්න."),12,"Soft").Gap(bottom:10),
            Bar(Btn(L("Review locally","දේශීයව පරීක්ෂා කරන්න"),() => ReviewCandidate(document.Text,"",false)),
                Btn(L("Extract trades with AI","AI මගින් ගනුදෙනු කියවන්න"),() => Ask(true))),
            Txt(L("For financial statements, dividend notices or corporate actions, ask the provider to list dates, terms, amounts and evidence. Only completed records can pass to import review.",
                "මූල්‍ය ප්‍රකාශ, ලාභාංශ හෝ සමාගම් ක්‍රියාමාර්ග පිළිබඳ දින, කොන්දේසි සහ මූලාශ්‍ර ඉල්ලන්න."),12,"Soft").Gap(top:8));
        return Col(Card(Pair(Col(Txt(provider == null ? L("Offline · AI disabled", "දේශීය · AI අක්‍රීයයි")
                : provider.Model + "   ·   " + AssistantClient.Address(provider.Address).Host,15,"Ink",true),
            Txt(L("Nothing is sent without your approval. This chat clears when the page reloads.",
                "ඔබේ අවසරය නැතිව කිසිවක් නොයවයි. පිටුව යළි විවෘත කළ විට සංවාදය මැකෙයි."),12,"Soft").Gap(top:5)),
            Btn(L("AI settings","AI සැකසුම්"),AssistantSettings))).Gap(bottom:14),Split(Card(chat),Card(docs),1.45));
    }

    static TextBox AssistantBox(string name,double height,bool readOnly)
    {
        var box = new TextBox
        {
            AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Height=height,IsReadOnly=readOnly,VerticalContentAlignment=VerticalAlignment.Top
        };
        AutomationProperties.SetName(box,name);
        return box;
    }

    string? BackgroundRead(string file)
    {
        string? result = null;
        string ocr = vm.Store.IsCloud && Path.GetExtension(file).Equals(".pdf",StringComparison.OrdinalIgnoreCase)
            ? "" : vm.Store.GetSecret("OCR");
        var loading = new Form(this,L("Reading locally","දේශීයව කියවමින්"),460,205);
        loading.Add(new ProgressBar { IsIndeterminate=true, Height=4 });
        loading.Loaded += async (_,_) =>
        {
            try
            {
                var text = await Task.Run(() => Importer.ReadText(file,ocr));
                if (loading.IsVisible) result=text;
            }
            catch(Exception e) { if (loading.IsVisible && !SessionLocked) Error(e.Message); }
            finally { if (loading.IsVisible) loading.Close(); }
        };
        loading.Run();
        return result;
    }

    string? ReviewedRequest(ProviderSettings config, string instructions, string payload, Window? owner=null,bool probe=false)
    {
        var address = AssistantClient.Address(config.Address);
        var review = new Form(owner??this,L("Review this request","ඉල්ලීම පරීක්ෂා කරන්න"),800,690);
        review.Note($"{address.AbsoluteUri}\n{config.Model}    ·    {(config.Key.Length > 0 ? "Bearer key attached" : "No key")}");
        review.Note(L("The provider will receive the instructions and text below. Check its privacy practices. Remove any information you wish to keep private.",
            "පහත උපදෙස් සහ පෙළ සැපයුම්කරුට යවනු ඇත. පුද්ගලික තොරතුරු ඉවත් කරන්න."));
        review.Text(L("Instructions","උපදෙස්"),instructions,true).IsReadOnly=true;
        var message = review.Text(L("Text to send","යැවිය යුතු පෙළ"),payload,true);
        message.IsReadOnly=probe;
        var consent = new CheckBox { Content=L("I approve sending this request to this provider once.",
            "මෙම ඉල්ලීම එක් වරක් යැවීමට මම එකඟ වෙමි."), Foreground=B("Ink") };
        message.TextChanged += (_,_) => consent.IsChecked=false;
        review.Add(consent);
        if (!review.Run(() =>
        {
            if (consent.IsChecked != true) throw new InvalidOperationException(L("Approve this request or cancel.", "ඉල්ලීම තහවුරු කරන්න හෝ අවලංගු කරන්න."));
            if (message.Text.Length > AssistantClient.MaxInput || string.IsNullOrWhiteSpace(message.Text))
                throw new ArgumentException($"Select 1 to {AssistantClient.MaxInput:N0} characters.");
            return true;
        },L("Send once","යවන්න"))) return null;
        var wait = new Form(owner??this,L("Waiting for provider","පිළිතුර ලැබෙන තුරු"),430,215);
        wait.Add(new ProgressBar { IsIndeterminate=true,Height=4 });
        string? result = null;
        using var stop = new CancellationTokenSource();
        wait.Closed += (_,_) => stop.Cancel();
        wait.Loaded += async (_,_) =>
        {
            try
            {
                var reply = await AssistantClient.SendAsync(address,config.Model,config.Key,instructions,message.Text,stop.Token);
                if (wait.IsVisible && !SessionLocked) result=reply;
            }
            catch(Exception e)
            {
                if (wait.IsVisible && !SessionLocked)
                    Error(e is InvalidOperationException or InvalidDataException ? e.Message :
                        L("The request did not complete. Check your connection, provider and model.",
                           "ඉල්ලීම අසාර්ථකයි. සම්බන්ධතාවය සහ සේවාව පරීක්ෂා කරන්න."));
            }
            finally { if (wait.IsVisible) wait.Close(); }
        };
        wait.Run();
        return result;
    }

    void ReviewCandidate(string text,string source,bool generated)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException(L("Open a file or paste text.", "ගොනුවක් හෝ පෙළක් ඇතුළත් කරන්න."));
        if (generated && text.StartsWith("```") && text.EndsWith("```") && text.Contains('\n'))
            text = text[(text.IndexOf('\n')+1)..^3].Trim();
        var f = new Form(this,L("Review extracted records","හඳුනාගත් වාර්තා පරීක්ෂා කරන්න"),865,680);
        f.Note(L("Check every field. Continue to matching and validation before choosing what to import. Nothing has been recorded.",
            "සෑම අගයක්ම පරීක්ෂා කරන්න. ආනයනයට පෙර ගැළපීම් සහ වලංගුභාවය බලන්න."));
        if (generated) f.Text(L("Original excerpt","මුල් පෙළ"),source,true).IsReadOnly=true;
        var rows = f.Text(generated ? L("AI draft · editable","AI කෙටුම්පත") : L("Extracted text","හඳුනාගත් පෙළ"),text,true);
        if (f.Run(() => !string.IsNullOrWhiteSpace(rows.Text),L("Continue to import review","ආනයනය පරීක්ෂා කරන්න")))
            ImportText(rows.Text);
    }
}
