using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Windows.Threading;

internal sealed partial class Studio
{
    readonly ProfileShelf shelf;
    int number;
    string name,tip="",appliedKey;
    bool modal,renaming,dirty,exporting;
    DateTime expire=DateTime.MinValue;
    void SyncListen(){if(session!=null)session.Listen(W.IsActive&&!mapping&&!modal,mapping?"仅显示手柄输入":"",W.IsActive&&mapping&&!modal);}
    void FlushEntry(){for(int j=0;j<fields.Length;j++)if(fields[j]!=null&&fields[j].IsKeyboardFocusWithin){Commit(j);return;}}
    internal FeelProfile Snapshot(){return new FeelProfile(levels,sticks,number,name);}
    void MarkDraft(){
        dirty=pending=true;persist.Stop();tip="";expire=DateTime.MinValue;
        if(!checking)persist.Start();
        ProfileState();
    }
    bool Save(){
        if(!pending||checking)return true;
        try{
            var p=Snapshot();shelf.Draft(p);pending=false;dirty=shelf.HasDraft(number);ProfileState();return true;
        }catch(Exception e){Warn(e.Message);return false;}
    }
    void Warn(string msg){
        tip=msg;expire=DateTime.UtcNow.AddSeconds(8);
        if(modal){
            var t=Get<TextBlock>("OverlayError");t.Text=msg;t.Visibility=Visibility.Visible;
        }
        ProfileState();
    }
    void Note(string msg){
        tip=msg;expire=DateTime.UtcNow.AddSeconds(3);ProfileState();
    }
    void ProfileState(){
        bool live=session!=null&&session.Linked;
        bool ok=live&&String.Equals(shelf.Active.Key,session.Applied,StringComparison.Ordinal);
        bool isCurrent=shelf.Active.Slot==number&&!dirty;
        var selectedText=Get<TextBlock>("ProfileTitle");
        string title=name+(dirty?"  ·  草稿":"");
        if(selectedText.Text!=title){selectedText.Text=title;selectedText.ToolTip=title;}
        Get<Button>("RevertProfile").IsEnabled=dirty;
        var actual=Get<TextBlock>("ActiveProfile");
        string summary=(live?(ok?"游戏已应用  ·  ":"正在同步  ·  "):"启动配置  ·  ")+shelf.Active.Name;
        if(actual.Text!=summary){actual.Text=summary;actual.ToolTip=summary;actual.Foreground=B(ok?"#8CE6CE":live?"#F5C28E":"#B1BEC8");}
        string status;
        if(DateTime.UtcNow<expire)status=tip;
        else if(pending)status="正在保存草稿…";
        else if(dirty)status="草稿已保留  ·  点「保存并应用」同步到游戏";
        else if(!isCurrent)status="正在试用这套配置  ·  游戏仍使用「"+shelf.Active.Name+"」";
        else if(live)status=ok?"已保存  ·  游戏已确认  ·  下一次动作使用当前参数":"配置已保存  ·  等待游戏确认";
        else if(session!=null&&session.View.Status=="游戏未连接工坊")status="已保存  ·  本局尚未连接，重开游戏后加载";
        else status=appliedKey==shelf.Active.Key?"已保存  ·  游戏启动时自动使用":"按 Ctrl + S 或点「保存并应用」同步配置";
        var saved=Get<TextBlock>("Saved");
        if(saved.Text!=status){
            saved.Text=status;saved.ToolTip=status;
            saved.Foreground=B(dirty?"#F0C185":ok?"#83DFC9":"#B1BDC4");
        }
    }
    void InitProfiles(){
        dirty=!checking&&shelf.HasDraft(number);ProfileState();
        Get<Button>("Profiles").Click+=delegate{ShowProfiles();};
        Get<Button>("CopyProfile").Click+=delegate{AskName(false);};
        Get<Button>("RenameProfile").Click+=delegate{AskName(true);};
        Get<Button>("CommitProfile").Click+=delegate{CommitProfile();};
        Get<Button>("RevertProfile").Click+=delegate{
            try{
                var before=shelf.Load(number,false);shelf.Discard(number);SwitchProfile(before,false);
                Note("已恢复此配置上一次保存的数值");
            }catch(Exception e){Warn(e.Message);}
        };
        Get<Button>("ImportProfile").Click+=delegate{Import();};
        Get<Button>("ShareProfile").Click+=delegate{Share();};
        Get<Button>("Dismiss").Click+=delegate{Dismiss();};
        Get<Border>("Shade").MouseDown+=delegate{Dismiss();};
        Get<Button>("DoName").Click+=delegate{FinishName();};
        Get<TextBox>("NewName").PreviewKeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;FinishName();}};
        Get<CheckBox>("SipTiming").Click+=delegate{
            bool yes=Get<CheckBox>("SipTiming").IsChecked==true;
            if(session!=null)session.Timing(yes);
            Get<TextBlock>("SipTestText").Text=yes?"↑  举起葫芦，约 700 ms 后吞咽。":"↑  立即试喝，感受水波来回散开。";
        };
    }
    internal void CommitProfile(){
        try{
            persist.Stop();
            var p=Snapshot();shelf.Apply(p);
            appliedKey=p.Key;dirty=pending=false;expire=DateTime.MinValue;ProfileState();
        }catch(Exception e){Warn("保存时出错，请核对当前配置。"+e.Message);}
    }
    internal void SwitchProfile(FeelProfile p,bool save){
        if(save&&!Save())return;
        persist.Stop();pending=false;
        if(!checking)shelf.Remember(p.Slot);
        number=p.Slot;name=p.Name;levels=p.Feel.Copy();sticks=p.Sticks.Copy();
        changing=changingSticks=true;
        Get<Slider>("DeadL").Value=sticks.Left;Get<Slider>("DeadR").Value=sticks.Right;
        Get<Slider>("Body").Value=levels.Body;Get<Slider>("Force").Value=levels.Force;
        changing=changingSticks=false;ShowValues();SetNumbers();
        Bank=new FeelBank(ini,levels);if(session!=null)session.Set(Bank);
        Select(selected);dirty=shelf.HasDraft(number);expire=DateTime.MinValue;ProfileState();
        Dismiss();
    }
    void OpenPanel(string title,string note,bool edit){
        modal=true;SyncListen();
        Get<TextBlock>("OverlayTitle").Text=title;
        Get<TextBlock>("OverlayNote").Text=note;
        Get<Panel>("Choices").Children.Clear();
        Get<TextBlock>("OverlayError").Visibility=Visibility.Collapsed;
        Get<Grid>("Overlay").Visibility=Visibility.Visible;
        Get<Grid>("EnterName").Visibility=edit?Visibility.Visible:Visibility.Collapsed;
        Get<ScrollViewer>("Scroller").Visibility=edit?Visibility.Collapsed:Visibility.Visible;
        Get<ScrollViewer>("Scroller").ScrollToTop();
        Get<Button>("Dismiss").Focus();
    }
    void Dismiss(){modal=false;Get<Grid>("Overlay").Visibility=Visibility.Collapsed;SyncListen();}
    void Choice(string label,string detail,bool current,Action click){
        var row=new Grid{Width=342};var primary=Label(label,14,current?"#A2F2DB":"#F0F1F0",true);
        primary.Width=212;primary.TextTrimming=TextTrimming.CharacterEllipsis;primary.HorizontalAlignment=HorizontalAlignment.Left;
        row.Children.Add(primary);
        var flag=Label(detail,12,current?"#86CCBA":"#C6D1D8",false);
        flag.HorizontalAlignment=HorizontalAlignment.Right;row.Children.Add(flag);
        var b=new Button{Content=row,Style=(Style)W.FindResource("Flat"),Margin=new Thickness(0,3,2,3),Height=45,ToolTip=label+"  "+detail};
        if(current){b.Background=B("#213E39");b.BorderBrush=B("#47776F");}
        b.Click+=delegate{try{click();}catch(Exception e){Warn(e.Message);}};
        Get<Panel>("Choices").Children.Add(b);
    }
    internal void ShowProfiles(){
        if(!Save())return;
        OpenPanel("切换配置","选择后可以直接试手感。每套配置的草稿单独保留，点「保存并应用」才会同步到游戏。",false);
        try{
            foreach(var item in shelf.Items()){
                var p=item;
                Choice(p.Name,(shelf.Active.Slot==p.Slot?"使用中  ":"")+(shelf.HasDraft(p.Slot)?"有草稿":p.Feel.Body+"% 力度"),number==p.Slot,delegate{SwitchProfile(shelf.Load(p.Slot,true),false);});
            }
        }catch(Exception e){Warn(e.Message);}
    }
    void AskName(bool rename){
        if(!Save())return;
        renaming=rename;
        OpenPanel(rename?"重命名配置":"另存为新配置",rename?"修改这套配置的名字。":"复制当前所有动作、扳机和左右摇杆设置，原配置保持不变。",true);
        var field=Get<TextBox>("NewName");field.Text=rename?name:"自定义 "+(shelf.Items().Count()+1);
        field.Focus();field.SelectAll();
    }
    void FinishName(){
        try{
            string caption=Get<TextBox>("NewName").Text.Trim();
            if(renaming){
                if(shelf.Items().Any(x=>x.Slot!=number&&String.Equals(x.Name,caption,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("已有同名配置。");
                var saved=shelf.Load(number,false).Rename(number,caption);
                saved.Save(shelf.PathFor(number,false));
                name=saved.Name;
                if(dirty)shelf.Draft(Snapshot());
                if(number==shelf.Active.Slot){
                    shelf.Apply(saved);if(dirty)shelf.Draft(Snapshot());
                }
                Dismiss();Note("配置已改名");return;
            }
            var p=shelf.Add(Snapshot(),caption);
            SwitchProfile(p,false);Note("已另存为「"+p.Name+"」  ·  点保存并应用切换到游戏");
        }catch(Exception e){Warn(e.Message);}
    }
    void Import(){
        if(!Save())return;
        var picker=new OpenFileDialog{Title="导入触感配置",Filter="只狼触感配置 (*.ini)|*.ini",CheckFileExists=true};
        if(picker.ShowDialog(W)!=true)return;
        try{
            var p=FeelProfile.Read(picker.FileName);
            // The recipient decides which input mode to use.
            p.Feel.Enabled=levels.Enabled;
            string n=p.Name;int i=2;
            while(shelf.Items().Any(x=>String.Equals(x.Name,n,StringComparison.OrdinalIgnoreCase))){
                n=p.Name.Substring(0,Math.Min(14,p.Name.Length))+" "+i++;
            }
            var imported=shelf.Add(p,n);
            SwitchProfile(imported,false);
            Note("已导入「"+imported.Name+"」  ·  点击保存并应用启用");
        }catch(Exception e){Warn("未导入。"+e.Message);}
    }
    internal void Share(){
        if(!Save())return;
        OpenPanel("导出分享","导出当前显示的参数，包含还没应用的调整。不含其他配置、存档或个人日志。完整包适用于 Windows 上的 Steam 1.06。",false);
        Choice("完整安装包  .zip","对方首次使用",true,delegate{Export(true);});
        Choice("仅当前配置  .ini","对方已有 4.0",false,delegate{Export(false);});
    }
    async void Export(bool full){
        if(exporting)return;
        var dlg=new SaveFileDialog{Title=full?"保存完整安装包":"保存触感配置",FileName=full?"只狼触感工坊-4.0.zip":"只狼触感配置.ini",Filter=full?"ZIP 安装包|*.zip":"工坊配置|*.ini",AddExtension=true,OverwritePrompt=true};
        if(dlg.ShowDialog(W)!=true)return;
        string path=dlg.FileName;
        try{
            if(!full&&String.Equals(Path.GetDirectoryName(path).TrimEnd('\\'),shelf.Root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new IOException("请把分享文件存到 Full 目录以外。");
            var p=Snapshot();
            exporting=true;Get<Button>("ShareProfile").IsEnabled=false;
            Dismiss();Note("正在导出…");
            if(full)await Task.Run(()=>ShareBundle.Make(Path.GetDirectoryName(shelf.Root),path,p));
            else p.Save(path);
            Note("已导出  ·  "+Path.GetFileName(path));
        }catch(Exception e){Warn("导出失败。"+e.Message);}
        finally{exporting=false;Get<Button>("ShareProfile").IsEnabled=true;}
    }
}
