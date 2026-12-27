namespace WaveSketch;

public sealed partial class Inspector
{
    void CaptionSettings(Segment s)
    {
        Choice("填充方式", ["纯色","斜纹","交叉网纹"], s.CrossHatch?2:s.Hatch?1:0,
            value => { s.Hatch=value>0; s.CrossHatch=value==2; });
        Number("不透明度 %",()=>s.FillOpacity,v=>s.FillOpacity=(int)v,0,100,whole:true);
        Section("分段文字样式", s.Text.Length>0);
        var style=s.TextStyle;
        Choice("对齐方式",["靠左","居中","靠右"],style.Align switch{"left"=>0,"right"=>2,_=>1},
            i=>style.Align=i switch{0=>"left",2=>"right",_=>"center"});
        Swatches("文字颜色",()=>style.Color,c=>style.Color=c,"textColor");
        CheckPair(("粗体",()=>style.Bold,b=>style.Bold=b), ("斜体",()=>style.Italic,b=>style.Italic=b));
        Number("水平偏移",()=>(decimal)style.ShiftX,n=>style.ShiftX=(float)n,-1000,1000);
        Number("垂直偏移",()=>(decimal)style.ShiftY,n=>style.ShiftY=(float)n,-1000,1000);
        Hint("下标写作 t_{SU}，上标写作 x^{2}。");
    }
}
