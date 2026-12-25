using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json.Nodes;

internal static class Program
{
    const string Feed = "https://raw.githubusercontent.com/dannyloper48-ops/xiv-essentials/main/repo.json";
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 128 * 1024 * 1024 };
    static string Field(JsonNode n, string k) => n[k]?.ToString() ?? "";
    static string Id(JsonNode n) => Field(n,"InternalName");
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
    static async Task<byte[]> Get(Uri url)
    {
        for (int i=0; i<6; i++)
        {
            Require(url.Scheme=="https" && url.IsDefaultPort && url.UserInfo=="", "Invalid URL");
            using var response = await Http.GetAsync(url);
            if ((int)response.StatusCode is >=300 and <400 && response.Headers.Location is Uri next)
            {
                var target = new Uri(url,next);
                Require(target.Host==url.Host || target.Host is "release-assets.githubusercontent.com"
                    or "objects.githubusercontent.com" or "github.com" or "raw.githubusercontent.com"
                    || target.Host.EndsWith(".playersync.io") || target.Host.EndsWith(".heliosphere.app")
                    || target.Host.EndsWith(".puni.sh"), "Unrecognized redirect to "+target.Host);
                url=target;
                continue;
            }
            if (((int)response.StatusCode >= 500 || (int)response.StatusCode==429) && i<4)
            {
                Console.WriteLine($"Retrying {url.Host} after {(int)response.StatusCode}");
                await Task.Delay(1500*(i+1));
                continue;
            }
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync();
        }
        throw new IOException("Redirect limit");
    }
    static void Closed() => Require(!Process.GetProcessesByName("ffxiv_dx11").Any()
        && !Process.GetProcessesByName("ffxiv").Any(), "Exit FFXIV completely and try again.");
    static bool Stable(JsonNode n) => Field(n,"DalamudApiLevel")=="15"
        && new[]{"IsHide","IsTestingExclusive","Disabled","ScheduledForDeletion"}.All(k=>
            Field(n,k)=="" || Field(n,k).Equals("false",StringComparison.OrdinalIgnoreCase))
        && (Field(n,"MinimumDalamudVersion")=="" || Version.Parse(Field(n,"MinimumDalamudVersion"))<=new Version(15,0,5,0));

    static void Install(string root, JsonNode entry, byte[] data)
    {
        string id=Id(entry), version=Field(entry,"AssemblyVersion");
        Require(Version.TryParse(version,out var v) && v.ToString()==version && Stable(entry),"Unsupported version");
        var stage=Directory.CreateTempSubdirectory("XIVSetup-").FullName;
        try
        {
            string temp=Path.Combine(stage,id), dir=Path.Combine(temp,version);
            Directory.CreateDirectory(dir);
            using var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read);
            long budget=512L*1024*1024;
            Require(zip.Entries.Count<=5000,"Too many files");
            foreach(var file in zip.Entries)
            {
                string rel=file.FullName.Replace('\\','/');
                if(rel.EndsWith('/')) continue;
                Require(!rel.Contains(':') && rel.Split('/').All(p=>p.Length>0 && p is not "." and not ".."
                    && !p.EndsWith('.') && !p.EndsWith(' ') && !Path.GetInvalidFileNameChars().Any(p.Contains)
                    && !System.Text.RegularExpressions.Regex.IsMatch(p,@"(?i)^(con|aux|nul|prn|com\d|lpt\d)(\.|$)")),
                    "Invalid archive path");
                var path=Path.GetFullPath(Path.Combine(dir,rel));
                Require(path.StartsWith(dir+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
                    && (budget-=file.Length)>=0,"Archive exceeds limits");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                file.ExtractToFile(path,false);
            }
            string manifest=Path.Combine(dir,id+".json");
            var n=JsonNode.Parse(File.ReadAllText(manifest))!;
            Require(Id(n)==id && Field(n,"AssemblyVersion")==version && Stable(n)
                && (Field(n,"WorkingPluginId")=="" || Guid.Parse(Field(n,"WorkingPluginId"))==Guid.Empty),
                "Package identity, version or API mismatch");
            _=AssemblyName.GetAssemblyName(Path.Combine(dir,id+".dll"));
            n["WorkingPluginId"]=Guid.NewGuid().ToString();
            n["InstalledFromUrl"]=Feed;
            n["Testing"]=false;
            File.WriteAllText(manifest,n.ToJsonString());
            Closed();
            Directory.Move(temp,Path.Combine(root,id)); // Never replace an existing directory.
        }
        finally { Directory.Delete(stage,true); }
    }

    static async Task<int> Main(string[] args)
    {
        bool test=args.SequenceEqual(new[]{"--test"});
        string? sandbox=null;
        try
        {
            Closed();
            Http.DefaultRequestHeaders.UserAgent.ParseAdd("XIVEssentialsSetup/1.0");
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"XIVLauncher","installedPlugins");
            if(test) root=sandbox=Directory.CreateTempSubdirectory().FullName;
            Require(Directory.Exists(root) && !File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint),
                "Expected standard Dalamud folder at "+root+". Launch Dalamud first.");
            using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("catalog")!;
            var known=JsonNode.Parse(stream)!.AsArray().OfType<JsonObject>().ToDictionary(Id);
            byte[] feed;
            try { feed=await Get(new Uri(Feed)); }
            catch (HttpRequestException)
            {
                var api = await Get(new Uri("https://api.github.com/repos/dannyloper48-ops/xiv-essentials/contents/repo.json?ref=main"));
                feed=Convert.FromBase64String(Field(JsonNode.Parse(api)!,"content"));
            }
            var list=JsonNode.Parse(feed)!.AsArray().OfType<JsonObject>()
                .OrderBy(n=>Id(n) switch { "Penumbra"=>0,"Glamourer"=>1,"MareSempiterne"=>2,_=>3 }).ToList();
            Require(list.Count>0 && list.Select(Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()==list.Count,"Invalid feed");
            Console.WriteLine("XIV Essentials  |  API 15\n"+root+"\n");
            foreach(var n in list)
            {
                Require(known.TryGetValue(Id(n),out var old),"New plugin requires review: "+Id(n));
                var url=new Uri(Field(n,"DownloadLinkInstall"));
                var prior=new Uri(Field(old!,"DownloadLinkInstall"));
                Require(url.Host==prior.Host && url.Scheme=="https" &&
                    (url.Host is not ("github.com" or "raw.githubusercontent.com") ||
                    url.Segments.Take(3).SequenceEqual(prior.Segments.Take(3))),"Source changed for "+Id(n));
                Console.WriteLine($"{(Directory.Exists(Path.Combine(root,Id(n)))?"KEEP":" ADD")}  {Field(n,"Name")}  {Field(n,"AssemblyVersion")}  {url.Host}");
            }
            if(!test)
            {
                Console.WriteLine("\nThird-party code includes automation and PlayerSync. Use may risk your account.");
                Console.WriteLine("Offline installation uses this batch approval instead of individual Dalamud prompts.");
                Console.WriteLine("Keep existing plugins and settings. Install all missing plugins? [Y/N]");
                if(Console.ReadKey(true).Key!=ConsoleKey.Y) return 0;
            }
            int failures=0, added=0;
            foreach(var n in list)
            {
                string id=Id(n);
                if(Directory.Exists(Path.Combine(root,id))) continue;
                try
                {
                    Closed();
                    if(id is "Glamourer" or "heliosphere-plugin" or "MareSempiterne")
                        Require(Directory.Exists(Path.Combine(root,"Penumbra")),"Requires Penumbra");
                    if(id=="MareSempiterne") Require(Directory.Exists(Path.Combine(root,"Glamourer")),"Requires Glamourer");
                    Console.WriteLine("Installing "+id);
                    var bytes=await Get(new Uri(Field(n,"DownloadLinkInstall")));
                    Install(root,n,bytes);
                    added++;
                    if(test)
                    {
                        var path=Path.Combine(root,id,Field(n,"AssemblyVersion"),id+".json");
                        var original=File.ReadAllText(path);
                        Require(Field(JsonNode.Parse(original)!,"InstalledFromUrl")==Feed,"Wrong source");
                        if(added==1)
                        {
                            try { Install(root,n,bytes); throw new Exception("Overwrite allowed"); }
                            catch(IOException) { Require(File.ReadAllText(path)==original,"Changed existing plugin"); }
                        }
                    }
                }
                catch(Exception e) { failures++; Console.WriteLine("FAILED "+id+" - "+e.Message); }
            }
            Console.WriteLine($"Added {added}, kept {list.Count-added-failures}, failed {failures}.");
            Console.WriteLine("Start FFXIV and check /xlplugins. Enable plugins as needed. Pair PlayerSync separately.");
            return failures==0 ? 0 : 1;
        }
        catch(Exception e) { Console.WriteLine(e.Message); return 1; }
        finally
        {
            if(sandbox!=null) Directory.Delete(sandbox,true);
            if(!test) { Console.WriteLine("Press Enter to close."); Console.ReadLine(); }
        }
    }
}
