using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Spielnotiz {
    sealed class SessionLog {
        const string Prefix="Session_";
        public readonly string Folder;
        readonly bool legacy;
        public string FileName {get {return Path.Combine(Folder,"Findings.md");}}

        SessionLog(string folder,bool old=false) {Folder=folder;legacy=old;}

        public override string ToString() {
            return legacy?"Legacy notes":Path.GetFileName(Folder).Replace("Sitzung_","Session_").Replace("_"," ");
        }

        // The app runs a single recorder. Never reuse a directory, even after a clock change.
        public static SessionLog Create(string parent,DateTime start) {
            string stem=Path.Combine(parent,Prefix+start.ToString("yyyy-MM-dd_HH-mm-ss",CultureInfo.InvariantCulture));
            string folder=stem;
            for(int i=2;Directory.Exists(folder) || File.Exists(folder);i++)
                folder=stem+"_"+i.ToString("D3",CultureInfo.InvariantCulture);
            var log=new SessionLog(folder);
            Directory.CreateDirectory(Path.Combine(folder,"Screenshots"));
            Directory.CreateDirectory(Path.Combine(folder,"Audio"));
            using(var file=new FileStream(log.FileName,FileMode.CreateNew,FileAccess.Write))
            using(var writer=new StreamWriter(file,new UTF8Encoding(false))) {
                writer.WriteLine("# Playtest notes · "+start.ToString("yyyy-MM-dd · HH:mm:ss"));
                writer.WriteLine();
                writer.WriteLine("Automatically transcribed. Check the audio recording if anything is unclear.");
                writer.WriteLine();
            }
            return log;
        }

        public static SessionLog[] List(string parent,string previous=null) {
            var roots=new[]{parent,previous}.Where(Directory.Exists).Distinct().ToArray();
            return roots.SelectMany(root=>Directory.GetDirectories(root,Prefix+"*")
                    .Concat(Directory.GetDirectories(root,"Sitzung_*")))
                .OrderByDescending(path=>Path.GetFileName(path).Substring(Prefix.Length),StringComparer.Ordinal)
                .Select(path=>new SessionLog(path))
                .Concat(roots.Select(root=>new SessionLog(root,true)))
                .Where(log=>File.Exists(log.FileName)).ToArray();
        }

        public int Count() {
            return File.ReadLines(FileName).Count(line=>Regex.IsMatch(line,@"^## .* · \d{8}-\d{6}-\d{3}$"));
        }
    }
}
