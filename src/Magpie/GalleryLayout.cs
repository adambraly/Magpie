namespace Magpie;

internal readonly record struct GalleryLayout(int Columns,int Rows){
    internal const int MinSize=135,MaxSize=720;
    internal const int StandardPreview=360,LargePreview=960;
    internal int Count=>Columns*Rows;
    internal int PreviewEdge(double width,double dpi)=>
        (width/Columns-13)*dpi>StandardPreview?LargePreview:StandardPreview;
    internal static GalleryLayout Fit(double width,double height,int size){
        size=Math.Clamp(size,MinSize,MaxSize);
        int columns=Math.Max(1,(int)Math.Round(width/size));
        int rows=Math.Max(1,(int)Math.Round(height/(size*.64+56)));
        return new(columns,rows);
    }
    internal static GalleryLayout Filmstrip(double width,double height)=>
        new(Math.Max(1,(int)Math.Round(width/115)),Math.Max(1,(int)Math.Round(height/85)));
    internal int FirstVisible(int current,int total)=>Math.Clamp(current-Columns/2,0,Math.Max(0,total-Count));
    internal string StripRange(int first,int total){
        int end=Math.Min(first+Count,total);
        string edge=first==0?"Top   ·   ":end==total?"Bottom   ·   ":"";
        return $"{edge}Thumbnails {first+1:N0}–{end:N0}";
    }
    internal int PageAt(int current,int total)=>Math.Clamp(current,0,Math.Max(0,total-1))/Count;
}
