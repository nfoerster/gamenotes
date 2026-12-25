using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Spielnotiz {
    sealed class SessionLog {
        const string Prefix="Sitzung_";
        public readonly string Folder;
        readonly bool legacy;
        public string FileName {get {return Path.Combine(Folder,"Findings.md");}}

        SessionLog(string folder,bool old=false) {Folder=folder;legacy=old;}

        public override string ToString() {
            return legacy?"Bisheriges Sammelprotokoll":Path.GetFileName(Folder).Replace("_"," ");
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
                writer.WriteLine("# Spielnotizen · "+start.ToString("dd.MM.yyyy · HH:mm:ss"));
                writer.WriteLine();
                writer.WriteLine("Automatisch transkribiert. Bei Unklarheiten die WAV-Aufnahme prüfen.");
                writer.WriteLine();
            }
            return log;
        }

        public static SessionLog[] List(string parent) {
            if(!Directory.Exists(parent)) return new SessionLog[0];
            return Directory.GetDirectories(parent,Prefix+"*")
                .OrderByDescending(path=>path,StringComparer.Ordinal)
                .Select(path=>new SessionLog(path))
                .Concat(new[]{new SessionLog(parent,true)})
                .Where(log=>File.Exists(log.FileName)).ToArray();
        }

        public int Count() {
            return File.ReadLines(FileName).Count(line=>Regex.IsMatch(line,@"^## .* · \d{8}-\d{6}-\d{3}$"));
        }
    }
}
