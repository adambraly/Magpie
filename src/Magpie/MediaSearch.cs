namespace Magpie;

// Parse once per edit, even when the current folder contains hundreds of thousands of files.
internal sealed class MediaSearch {
    readonly List<Func<Asset,bool>> terms=[];
    public bool Empty=>terms.Count==0;
    public bool Matches(Asset file){
        foreach(var test in terms)if(!test(file))return false;
        return true;
    }
    public MediaSearch(string query){
        int i=0;
        void Spaces(){while(i<query.Length&&char.IsWhiteSpace(query[i]))i++;}
        bool Take(char c){
            if(i>=query.Length||query[i]!=c)return false;
            i++;return true;
        }
        while(i<query.Length){
            Spaces();
            if(i==query.Length)break;
            bool exclude=Take('-'),tag=Take('#');
            if(tag)Spaces();
            bool quoted=Take('"');
            int start=i;
            if(quoted){
                while(i<query.Length&&query[i]!='"')i++;
            }else{
                // #road trip is one tag phrase. A new filter ends it, as in #road trip .mp4.
                while(i<query.Length){
                    if(char.IsWhiteSpace(query[i])){
                        if(!tag)break;
                        Spaces();
                        if(i==query.Length||query[i] is '#' or '-' or '.' or '>' or '<' or '"' ||
                            query.AsSpan(i).StartsWith("is:favorite",StringComparison.OrdinalIgnoreCase))break;
                    }else i++;
                }
            }
            string value=query[start..i].Trim();
            bool exact=quoted&&Take('"');
            if(value.Length==0&&!tag)continue;
            var test=Term(value,tag,quoted,exact);
            terms.Add(exclude?file=>!test(file):test);
        }
    }
    static Func<Asset,bool> Term(string value,bool tag,bool quoted,bool exact){
        if(tag){
            if(value.Length==0)return file=>file.Data.Tags.Count!=0;
            return file=>{
                foreach(var name in file.Data.Tags)
                    if(exact?CI.Equals(name,value):name.Contains(value,StringComparison.OrdinalIgnoreCase))return true;
                return false;
            };
        }
        if(!quoted){
            if(value.StartsWith('.')){
                string extension=value[1..];
                return file=>CI.Equals(file.Ext,extension);
            }
            if(value.StartsWith('>')&&double.TryParse(value.AsSpan(1),out double min))return file=>file.Bytes>min*1048576;
            if(value.StartsWith('<')&&double.TryParse(value.AsSpan(1),out double max))return file=>file.Bytes<max*1048576;
            if(CI.Equals(value,"is:favorite"))return file=>file.Data.Favorite;
        }
        return file=>{
            if(file.FileName.Contains(value,StringComparison.OrdinalIgnoreCase))return true;
            foreach(var name in file.Data.Tags)
                if(name.Contains(value,StringComparison.OrdinalIgnoreCase))return true;
            return false;
        };
    }
}
