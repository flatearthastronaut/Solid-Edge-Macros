using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace BasicDetailAssist {
 public static class Naming {
  public static string[] Suggest(string path,Dictionary<string,string> properties){
   string stem=Path.GetFileNameWithoutExtension(path),drawing="",detail="",description=stem;
   var match=Regex.Match(stem,@"^(?<desc>.+)_(?<dwg>\d+)(?:-(?<det>\d+))?$",RegexOptions.IgnoreCase);
   if(match.Success){description=match.Groups["desc"].Value;drawing=match.Groups["dwg"].Value;detail=match.Groups["det"].Value;}
   if(properties!=null){
    var p=new Dictionary<string,string>(properties,StringComparer.OrdinalIgnoreCase);string value;
    foreach(string key in new[]{"Document Number","DocumentNumber"})if(p.TryGetValue(key,out value)){
     var full=Regex.Match(value.Trim(),@"^(?:DWG\s*#?\s*|STD\s*#?\s*)?(?<dwg>\d+)-(?<det>\d+)$",RegexOptions.IgnoreCase);
     if(full.Success){drawing=full.Groups["dwg"].Value;detail=full.Groups["det"].Value;break;}
    }
    if(p.TryGetValue("drawing number",out value)){var n=Regex.Match(value.Trim(),@"^(?:DWG\s*#?\s*|STD\s*#?\s*)?(?<dwg>\d+)-?$",RegexOptions.IgnoreCase);if(n.Success)drawing=n.Groups["dwg"].Value;}
    if(p.TryGetValue("detail number",out value)&&Regex.IsMatch(value.Trim(),@"^\d+$"))detail=value.Trim();
    if(p.TryGetValue("description",out value)&&!String.IsNullOrWhiteSpace(value)&&value.Trim()!="-")description=value.Trim();
   }
   return new[]{drawing,detail,description};
  }
 }
}
