using System.Windows;
using System.Windows.Controls;
using static Ember.UI;

namespace Ember;
public partial class MainWindow
{
    readonly DateTime previewFrom=DateTime.UtcNow.AddSeconds(-35);
    int swapPage,swapPages;
    long nextSwapPage;
    Swap? newestSwap;
    Swap[] VisibleSwaps()
    {
        if(loading||data.Offline||data.Logging==false||file?.Pending==true)return [];
        // Without a confirmed bag cell, never revive old hover comparisons on startup.
        return data.Role.Swaps.Items.Where(x=>sample||x.Cell!=null||x.Trial.At>=previewFrom)
            .OrderBy(x=>x.Recheck).ThenByDescending(x=>x.Trial.At).ToArray();
    }
    string ItemLabel(Swap swap)
    {
        var t=swap.Trial;
        string name=book.Name(t.Id);
        return name.StartsWith("装备 #")||name.StartsWith("物品 #")?swap.Part+" #"+t.Id:name;
    }
    void CycleSwaps()
    {
        if(overlay==null||swapPages<2||Environment.TickCount64<nextSwapPage)return;
        if(!ClickThrough&&overlay.IsMouseOver)return;
        NextSwaps();
    }
    void NextSwaps()
    {
        swapPage=(swapPage+1)%Math.Max(1,swapPages);
        nextSwapPage=Environment.TickCount64+6000;UpdateOverlay();
    }
    StackPanel SwapRows(Swap[] items,bool passive)
    {
        var rows=V();
        int capacity=prefs.Folded?2:SystemParameters.WorkArea.Height<720?3:5;
        int pages=(items.Length+capacity-1)/capacity;
        if(newestSwap!=items.FirstOrDefault()||pages!=swapPages)
        {
            swapPage=0;nextSwapPage=Environment.TickCount64+6000;newestSwap=items.FirstOrDefault();
        }
        swapPages=pages;
        if(items.Length==0)return rows;
        int fresh=items.Count(x=>!x.Recheck);
        string label=fresh>0?"建议更换 "+fresh+" 件":"";
        if(fresh<items.Length)label+=(fresh>0?"  ·  ":"")+"待复核 "+(items.Length-fresh)+" 件";
        var heading=T(label,13,fresh>0?Mint:Orange,true);
        string page=pages>1?$"{swapPage+1} / {pages}":"";
        var head=passive?Cols([1,0],heading,T(page,12,White)):
            Cols([1,0],LineButton(heading,()=>OpenAt(3)),pages>1?Btn(page+"  ›",NextSwaps,false,"",true):Btn("清单",()=>OpenAt(3),false,"",true));
        rows.Put(head);
        foreach(var swap in items.Skip(swapPage*capacity).Take(capacity))
        {
            string location=swap.Cell is int n?"格 "+n:"预览";
            var name=T(location+"  "+ItemLabel(swap),12.5,White,true);
            name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
            string delta=swap.Change;
            if(swap.Recheck)delta="待复核";
            var row=Cols([1,0],name,T(delta,12,swap.Recheck?Orange:Mint,true));
            row.ToolTip=swap.Place+"   "+swap.Part+"   "+book.Name(swap.Trial.Id)+"\n"+swap.Trial.Summary;
            rows.Put(row.Gap(top:5));
        }
        return rows;
    }
    void SwapCard()
    {
        var swaps=VisibleSwaps();
        if(swaps.Length==0)return;
        int active=swaps.Count(x=>!x.Recheck);
        var body=V(Header("换装清单",Badge($"建议更换 {active} 件    ·    待复核 {swaps.Length-active} 件",active>0)),Divider());
        double[] widths=[1.05,1.18,1.9,1.55,1.55,1.15];
        body.Put(Table(widths,["来源 / 格号","部位","装备","DPS 变化","防御变化","建议"],true));
        var list=V();
        foreach(var x in swaps)
        {
            var t=x.Trial;
            var row=Table(widths,[x.Place,x.Part,book.Name(t.Id),Trial.Delta(t.Offense,t.Attack),
                Trial.Delta(t.Survival,t.Defense),x.Recheck?"待复核":"建议更换"],false,x.Recheck?Orange:Mint,false);
            list.Put(LineButton(row,()=>ShowText($"{x.Place}    {x.Part}    {book.Name(t.Id)}   ·   {t.At.ToLocalTime():HH:mm:ss}\n{t.Summary}\n"+
                (x.Recheck?"角色面板已有变化，请在背包中重新查看这件装备。":t.Guidance(report.Deaths)))));
        }
        body.Put(new ScrollViewer{Content=list,MaxHeight=240,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
            WrapText("格号沿用游戏日志，从 0 开始。预览表示还不能确定背包位置。面板变化后请重新查看待复核的装备，确认抗性和关键词缀。").Gap(top:9));
        Body.Put(Panel(body,16).Gap(bottom:14));
    }
}
