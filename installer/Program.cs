using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json.Nodes;

internal static partial class Program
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
    static async Task<byte[]> Fetch(Uri url)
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
                Report($"Retrying {url.Host} after {(int)response.StatusCode}");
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

    static void Stage(string stage, JsonNode entry, byte[] data)
    {
        string id=Id(entry), version=Field(entry,"AssemblyVersion");
        Require(Version.TryParse(version,out var v) && v.ToString()==version && Stable(entry),"Unsupported version");
        Require(Convert.ToHexString(SHA256.HashData(data)) == Hashes[id],
            id+" archive SHA-256 changed. Get a reviewed setup release.");
        string temp=Path.Combine(stage,id), dir=Path.Combine(temp,version);
        Directory.CreateDirectory(dir);
        using var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read);
        long budget=512L*1024*1024;
        Require(zip.Entries.Count<=5000,"Too many files");
        foreach(var file in zip.Entries)
        {
            string rel=file.FullName.Replace('\\','/');
            Require((file.ExternalAttributes & 0x400)==0 && ((file.ExternalAttributes >> 16) & 0xf000)!=0xa000,"Archive link rejected");
            bool folder=rel.EndsWith('/');
            if(folder) rel=rel[..^1];
            Require(!rel.Contains(':') && rel.Split('/').All(p=>p.Length>0 && p is not "." and not ".."
                && !p.EndsWith('.') && !p.EndsWith(' ') && !Path.GetInvalidFileNameChars().Any(p.Contains)
                && !System.Text.RegularExpressions.Regex.IsMatch(p,@"(?i)^(con|aux|nul|prn|com\d|lpt\d)(\.|$)")),
                "Invalid archive path");
            var path=Path.GetFullPath(Path.Combine(dir,rel));
            Require(path.StartsWith(dir+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
                && (budget-=file.Length)>=0,"Archive exceeds limits");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if(folder) continue;
            using var input=file.Open();
            using var output=new FileStream(path,FileMode.CreateNew);
            var buffer=new byte[81920];
            long remaining=file.Length;
            int count;
            while((count=input.Read(buffer))>0)
            {
                Require((remaining-=count)>=0,"Entry exceeds declared size");
                output.Write(buffer,0,count);
            }
            Require(remaining==0,"Incomplete entry");
        }
        string manifest=Path.Combine(dir,id+".json");
        var n=JsonNode.Parse(File.ReadAllText(manifest),documentOptions:
            new JsonDocumentOptions { AllowDuplicateProperties=false })!.AsObject();
        var reference=VerifyDll(Path.Combine(dir,id+".dll"),id,v!);
        // Only this reviewed archive omits the field. Never replace a conflicting value.
        if(id=="CustomizePlus" && version=="2.2.1.3" && !n.ContainsKey("DalamudApiLevel")
            && reference==new Version(15,0,3,4) && Hashes[id]=="7E0640088A863D9A12EE249A4DB182E0A6F7BD9A0A24F8FD1A5EB6D1FACD698C")
            n["DalamudApiLevel"]=15;
        Require(Id(n)==id && Field(n,"AssemblyVersion")==version && Stable(n)
            && (Field(n,"WorkingPluginId")=="" || Guid.Parse(Field(n,"WorkingPluginId"))==Guid.Empty),
            "Package identity, version or API mismatch");

        n["WorkingPluginId"]=Guid.NewGuid().ToString();
        n["InstalledFromUrl"]=Feed;
        n["Testing"]=false;
        File.WriteAllText(manifest,n.ToJsonString());
        Report($"{id} {version} | {zip.Entries.Count} entries | API 15 | Dalamud {reference} | SHA-256 OK");
    }

    static Version VerifyDll(string path,string id,Version version)
    {
        using var pe=new PEReader(File.OpenRead(path));
        var md=pe.GetMetadataReader();
        var assembly=md.GetAssemblyDefinition();
        Require(md.GetString(assembly.Name)==id && assembly.Version==version,id+" DLL identity mismatch");
        var reference=md.AssemblyReferences.Select(md.GetAssemblyReference)
            .Single(r=>md.GetString(r.Name)=="Dalamud").Version;
        Require(reference.Major==15 && reference<=new Version(15,0,5,0),id+" incompatible Dalamud reference");
        return reference;
    }

    static Stream Resource(string name)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
    static Dictionary<string,string> LoadHashes()
    {
        using var reader=new StreamReader(Resource("hashes"));
        return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries)
            .Select(line=>line.Trim().Split(' ')).ToDictionary(x=>x[1],x=>x[0]);
    }
    static readonly Dictionary<string,string> Hashes=LoadHashes();
    static readonly string[] Order=["Penumbra","Glamourer","CustomizePlus","SimpleHeels","Moodles","MareSempiterne"];
    static List<JsonObject> Plan()
    {
        using var stream=Resource("catalog");
        var list=JsonNode.Parse(stream)!.AsArray().Select(n=>n!.AsObject())
            .OrderBy(n=>Array.IndexOf(Order,Id(n)) switch { -1=>Order.Length, var i=>i }).ToList();
        Require(list.Count==Hashes.Count && list.Count>0 &&
            list.Select(Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()==list.Count,"Incomplete catalog");
        foreach(var n in list)
        {
            Require(Hashes.ContainsKey(Id(n)) && System.Text.RegularExpressions.Regex.IsMatch(Id(n),@"\A[A-Za-z0-9_-]+\z")
                && Stable(n),"Unsupported catalog entry "+Id(n));
        }
        return list;
    }

    static async Task<byte[]> Download(Uri url)
    {
        for(int i=1;;i++)
        {
            try { return await Fetch(url); }
            catch(Exception e) when(i<3 && (e is TaskCanceledException or HttpRequestException {StatusCode:null}))
            {
                Report($"Retry {i} for {url.Host}");
                await Task.Delay(i*1500);
            }
        }
    }

    // Assigned only by --test to its private, newly created directory.
    static string? testRoot;
    static void CheckRoot(string root)
    {
        if(root!=testRoot) Closed();
        Require(Directory.Exists(root) && !File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint),
            "Expected standard Dalamud folder at "+root+". Launch Dalamud first.");
    }

    static void Prerequisites(string root,string stage,string id)
    {
        string[] needs=id switch {
            "MareSempiterne"=>["Penumbra","Glamourer"],
            "Glamourer" or "heliosphere-plugin"=>["Penumbra"],
            _=>[]
        };
        foreach(var dep in needs)
        {
            if(Directory.Exists(Path.Combine(stage,dep))) continue;
            var folder=Path.Combine(root,dep);
            Require(Directory.Exists(folder) && !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint),
                "Missing prerequisite "+dep);
            var dir=Directory.GetDirectories(folder).Where(d=>Version.TryParse(Path.GetFileName(d),out _))
                .MaxBy(d=>Version.Parse(Path.GetFileName(d)));
            Require(dir!=null,"Repair "+dep+" in /xlplugins.");
            var n=JsonNode.Parse(File.ReadAllText(Path.Combine(dir!,dep+".json")))!;
            Require(Id(n)==dep && Stable(n) && Field(n,"AssemblyVersion")==Path.GetFileName(dir),
                "Check existing "+dep+" in /xlplugins.");
            VerifyDll(Path.Combine(dir!,dep+".dll"),dep,Version.Parse(Path.GetFileName(dir!)));
        }
    }

    static void Commit(string root,string stage,List<string> pending)
    {
        var added=new Stack<string>();
        try
        {
            foreach(var id in pending)
            {
                CheckRoot(root);
                Directory.Move(Path.Combine(stage,id),Path.Combine(root,id));
                added.Push(id);
            }
        }
        catch(Exception error)
        {
            var left=new List<string>();
            foreach(var id in added)
            {
                try
                {
                    CheckRoot(root);
                    Directory.Move(Path.Combine(root,id),Path.Combine(stage,id));
                }
                catch(Exception e) { left.Add(id+" ("+e.Message+")"); }
            }
            throw new IOException(error.Message+(left.Count==0 ? " Batch rolled back." :
                " Rollback incomplete. Inspect "+string.Join(", ",left)),error);
        }
    }

    static Action<string> Report=Console.WriteLine;
    static Action<int,string,string> Update=(_,_,_)=>{};
    static async Task<int> Run(string root,List<JsonObject> list)
    {
        CheckRoot(root);
        var stage=Directory.CreateTempSubdirectory("XIVSetup-").FullName;
        var pending=new List<string>();
        try
        {
            for(int i=0;i<list.Count;i++)
            {
                CheckRoot(root);
                var entry=list[i];
                string id=Id(entry);
                if(Directory.Exists(Path.Combine(root,id)))
                {
                    Update(i,id,"Kept");
                    continue;
                }
                try
                {
                    Prerequisites(root,stage,id);
                    Update(i,id,"Downloading");
                    var data=await Download(new Uri(Field(entry,"DownloadLinkInstall")));
                    Update(i,id,"Checking");
                    Stage(stage,entry,data);
                    pending.Add(id);
                    Update(i,id,"Ready");
                }
                catch(Exception e) { throw new IOException(id+" — "+e.Message,e); }
            }
            Report("Applying verified packages…");
            Commit(root,stage,pending);
            foreach(var id in pending) Update(list.FindIndex(n=>Id(n)==id),id,"Installed");
            Report($"Added {pending.Count}, kept {list.Count-pending.Count}, failed 0.");
            return pending.Count;
        }
        finally { Directory.Delete(stage,true); }
    }

    static async Task Test(List<JsonObject> list)
    {
        var root=testRoot=Directory.CreateTempSubdirectory("XIVTest-").FullName;
        try
        {
            Require(await Run(root,list)==list.Count,"Incomplete installation");
            var originals=new Dictionary<string,string>();
            foreach(var entry in list)
            {
                var id=Id(entry);
                var path=Path.Combine(root,id,Field(entry,"AssemblyVersion"),id+".json");
                var n=JsonNode.Parse(originals[path]=File.ReadAllText(path))!;
                Require(Stable(n) && Field(n,"InstalledFromUrl")==Feed && Guid.Parse(Field(n,"WorkingPluginId"))!=Guid.Empty,"Invalid local metadata");
            }
            Require(await Run(root,list)==0 && originals.All(x=>File.ReadAllText(x.Key)==x.Value),"Reinstall changed existing files");
            var stage=Directory.CreateDirectory(Path.Combine(root,"stage")).FullName;
            Directory.CreateDirectory(Path.Combine(stage,"Probe"));
            Directory.CreateDirectory(Path.Combine(stage,"Penumbra"));
            try { Commit(root,stage,["Probe","Penumbra"]); throw new Exception("Overwrite allowed"); }
            catch(IOException) { Require(!Directory.Exists(Path.Combine(root,"Probe")) && Directory.Exists(Path.Combine(stage,"Probe"))
                && originals.All(x=>File.ReadAllText(x.Key)==x.Value),"Rollback failed"); }
            try { Stage(stage,list[0],[1,2,3]); throw new Exception("Corruption accepted"); }
            catch(InvalidDataException e) when(e.Message.Contains("SHA-256")) {}
            Report("PASS: install, skip, conflict rollback, tamper rejection");
        }
        finally { testRoot=null; Directory.Delete(root,true); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("XIVEssentialsSetup/1.1");
        bool test=args.SequenceEqual(["--test"]);
        if(args.Length>0 && !test) return 2;
        try
        {
            var list=Plan();
            if(test) Test(list).GetAwaiter().GetResult();
            else
            {
                ApplicationConfiguration.Initialize();
                var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"XIVLauncher","installedPlugins");
                Application.Run(new SetupWindow(root,list));
            }
            return 0;
        }
        catch(Exception e)
        {
            if(test) Console.Error.WriteLine(e);
            else MessageBox.Show(e.Message,"XIV Essentials");
            return 1;
        }
    }
}
