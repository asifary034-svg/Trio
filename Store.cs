using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Linq;

namespace SlotDesk
{
    public sealed class Profile
    {
        public string Name {get;set;}
        public string Project {get;set;}
        public string Id {get;set;}
        public int Alert {get;set;}
        public Dictionary<string,int> Shares {get;set;}
        public Allowance Ledger {get;set;}
        public List<QualitySample> Checks {get;set;}
        public Profile()
        {
            Alert=10;
            Shares=new Dictionary<string,int>();
            Ledger=new Allowance();
            Checks=new List<QualitySample>();
        }
        public int Percent(string project)
        {
            int value;
            return project!=null && Shares.TryGetValue(project,out value) ? value : 0;
        }
        internal bool Low(Account a)
        {
            return Alert>0 && ((a.First!=null && a.First.Remaining<=Alert) ||
                (a.Second!=null && a.Second.Remaining<=Alert));
        }
    }

    sealed class Store
    {
        const int DefaultCount=5;
        public readonly string Root;
        readonly string settings;
        public List<Profile> Slots;

        public Store(string path)
        {
            Root = Path.GetFullPath(path);
            settings = Path.Combine(Root, "profiles.json");
            Slots = new List<Profile>();
            CheckFolder(Root);
            if (!File.Exists(settings))
            {
                for (int i=1; i<=DefaultCount; i++) Slots.Add(new Profile { Name = "账号 " + i.ToString("00") });
                return;
            }
            var items = new JavaScriptSerializer().Deserialize<List<Profile>>(File.ReadAllText(settings, Encoding.UTF8));
            if (items == null) throw new InvalidDataException();
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                Guid guid;
                if (item == null || string.IsNullOrWhiteSpace(item.Name) || item.Name.Length>24 ||
                    (item.Id != null && (!Guid.TryParseExact(item.Id, "N", out guid) || !ids.Add(item.Id)))
                    || item.Alert<0 || item.Alert>100 || item.Shares==null || item.Ledger==null ||
                    item.Shares.Any(pair=>!Path.IsPathRooted(pair.Key) || pair.Value<0 || pair.Value>100) ||
                    item.Shares.Values.Sum()>100)
                    throw new InvalidDataException();
                item.Ledger.Stop();
                item.Checks=(item.Checks??new List<QualitySample>()).Where(c=>c!=null &&
                    (c.Correct==null || c.Correct.Length==QualityQuiz.Labels.Length) &&
                    (c.Suite==QualityQuiz.Version || c.Suite==QualitySample.RouteSuite)).Take(20).ToList();
                if(item.Percent(item.Project)==0) item.Project=item.Shares.FirstOrDefault(x=>x.Value>0).Key;
            }
            Slots = items;
        }

        static void CheckFolder(string folder)
        {
            if (Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                throw new Notice("账号目录是链接，请使用独立的本地目录。");
        }

        public void Save()
        {
            CheckFolder(Root);
            Directory.CreateDirectory(Root);
            string temp = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(Slots), new UTF8Encoding(false));
            for (int attempt=0;;attempt++)
            {
                try
                {
                    if (File.Exists(settings)) File.Replace(temp, settings, null);
                    else File.Move(temp, settings);
                    break;
                }
                catch (IOException)
                {
                    if (attempt>=4 || !File.Exists(temp)) throw;
                    System.Threading.Thread.Sleep(35*(attempt+1));
                }
                catch (UnauthorizedAccessException)
                {
                    if (attempt>=4 || !File.Exists(temp)) throw;
                    System.Threading.Thread.Sleep(35*(attempt+1));
                }
            }
        }

        public string Home(int i)
        {
            var entry = Slots[i];
            if (entry.Id == null) return null;
            CheckFolder(Root);
            var dir = Path.Combine(Root, "account-" + entry.Id);
            CheckFolder(dir);
            if (!Directory.Exists(dir)) throw new Notice("找不到账号目录，请还原本地资料后重试。");
            return dir;
        }

        public string Prepare(int i)
        {
            var slot = Slots[i];
            if (slot.Id != null) return Home(i);
            CheckFolder(Root);
            string id = Guid.NewGuid().ToString("N");
            string dir = Path.Combine(Root, "account-" + id);
            Directory.CreateDirectory(dir);
            CheckFolder(dir);
            using (var f = new FileStream(Path.Combine(dir, "config.toml"), FileMode.CreateNew, FileAccess.Write))
            using (var w = new StreamWriter(f, new UTF8Encoding(false)))
            {
                w.WriteLine("cli_auth_credentials_store = \"auto\"");
            }
            slot.Id = id;
            try { Save(); }
            catch { slot.Id = null; throw; }
            return dir;
        }

        public void Detach(int i)
        {
            var old = Slots[i];
            Slots[i] = new Profile { Name = "账号 " + (i+1).ToString("00") };
            try { Save(); }
            catch { Slots[i] = old; throw; }
        }
    }
}
