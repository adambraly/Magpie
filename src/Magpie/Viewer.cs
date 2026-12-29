using System.Windows.Threading;
namespace Magpie;
public partial class Shell {
    Player? player;
    DispatcherTimer tick=new(){Interval=TimeSpan.FromMilliseconds(180)};
    CancellationTokenSource media=new();
    bool seeking,fullscreen,sliding,ended,adjusting;
    DateTime slideStart,saveAt;
    Button play=null!,loop=null!,slideshow=null!;
    TextBlock times=null!;
    ComboBox rate=null!;
    long pointA=-1,pointB=-1;
    double zoom=1,px,py;Point? drag;
    WindowState originalState;
    bool IsFilm=>current?.Movie==true;
    void InitPlayer(){
        InitRename();
        tick.Tick+=(_,_)=>OnTick();tick.Start();
        Seek.PreviewMouseLeftButtonDown+=(_,_)=>seeking=true;
        Seek.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler((_,_)=>{if(seeking)SeekCurrent();seeking=false;}),true);
        Seek.ValueChanged+=(_,_)=>{if(!adjusting&&!seeking)SeekCurrent();};
        Stage.MouseWheel+=(_,e)=>Magnify(e.Delta>0?1.2:1/1.2);
        Stage.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)Full();else if(!IsFilm){drag=e.GetPosition(Stage);Stage.CaptureMouse();}};
        Stage.MouseMove+=(_,e)=>{if(drag.HasValue&&e.LeftButton==MouseButtonState.Pressed){var p=e.GetPosition(Stage);px+=p.X-drag.Value.X;py+=p.Y-drag.Value.Y;drag=p;TransformPhoto();}};
        Stage.MouseLeftButtonUp+=(_,_)=>{drag=null;Stage.ReleaseMouseCapture();};
    }
    void TransformPhoto(){
        var tr=new TransformGroup();tr.Children.Add(new ScaleTransform(zoom,zoom));tr.Children.Add(new TranslateTransform(px,py));Photo.RenderTransform=tr;
        Photo.LayoutTransform=new RotateTransform(current?.Data.Rotation??0);
    }
    void Magnify(double scale){if(IsFilm)return;zoom=scale==0?1:Math.Clamp(zoom*scale,.15,20);if(scale==0)px=py=0;TransformPhoto();}
    void Remember(){
        if(current?.Movie!=true||player?.Active!=true)return;
        long t=player.Time,len=player.Length;
        if(t<1000&&!ended)return;
        current.Data.Resume=!ended&&len>10000&&t>2000&&t<len-3000?t:0;db.Put(current);
    }
    void StopMedia(){
        EndRename();
        animation=null;media.Cancel();Remember();player?.Stop();Film.Visibility=Visibility.Collapsed;Photo.Source=null;
        pointA=pointB=-1;ended=seeking=false;
    }
    sealed record VideoPosition(string File,long Time,bool Paused);
    VideoPosition? VideoHere(){
        if(current?.Movie!=true||player?.Active!=true)return null;
        int state=player.State;
        return state is 3 or 4?new(current.FileName,player.Time,state==4):null;
    }
    async void ChooseItem(int n,bool force=false,VideoPosition? playback=null){
        if(view.Count==0)return;
        index=(n%view.Count+view.Count)%view.Count;var next=view[index];
        if(playback?.File!=next.FileName)playback=null;
        bool changed=force||playback!=null||current?.FileName!=next.FileName||current?.Stamp!=next.Stamp||current?.Bytes!=next.Bytes;
        if(changed)StopMedia();current=next;cfg.Last=current.FileName;
        Position.Text=$"{index+1:N0} of {view.Count:N0}";
        if(changed)DrawControls();
        DrawInfo();
        if(!changed)return;
        media=new();var token=media.Token;
        slideStart=saveAt=DateTime.UtcNow;
        MediaError.Text="";zoom=1;px=py=0;TransformPhoto();
        adjusting=true;Seek.Value=0;Seek.Maximum=1;adjusting=false;
        try{
            if(IsFilm){
                Film.Visibility=Visibility.Visible;
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                if(token.IsCancellationRequested)return;
                Film.UpdateLayout();
                if(Film.Handle==0)throw new IOException("Video surface unavailable. Try reopening the file.");
                player??=new Player();
                player.Start(next.FileName,Film.Handle,playback?.Time??next.Data.Resume,cfg.Volume,playback?.Paused??(!cfg.Autoplay&&!sliding));
                player.Rate(1);
            }else if(next.Ext is "gif" or "webp"){
                MediaError.Text=next.Ext=="gif"?"Loading GIF…":"Loading WebP…";
                await ShowAnimation(next,token);
            }else{
                MediaError.Text="Loading…";
                var src=await Pictures.Load(next,false,token);
                if(token.IsCancellationRequested)return;
                Photo.Source=src;MediaError.Text="";slideStart=DateTime.UtcNow;
                PathLabel.Text+="   ·   "+src.PixelWidth+" × "+src.PixelHeight;
            }
        }catch(Exception ex)when(!token.IsCancellationRequested){
            if(animation!=null){animation=null;DrawControls();}
            Film.Visibility=Visibility.Collapsed;MediaError.Text="Unable to display "+next.Name+".\n"+ex.GetBaseException().Message;
        }catch(OperationCanceledException){}catch(Exception)when(token.IsCancellationRequested){}
    }
    void DrawInfo(){
        if(current==null)return;
        Asset a=current;
        FileTitle.Text=a.Name;RenameButton.ToolTip=a.FileName+"\nClick to rename  ·  F2";
        PathLabel.Text=a.Sub+"   ·   "+a.Dir;PathLabel.ToolTip=a.FileName;
        Actions.Children.Clear();
        Button star=IconBtn(a.Data.Favorite?"\uEB52":"\uEB51","Favorite  ·  F",Favorite);
        if(a.Data.Favorite)star.Content=new TextBlock{Text="♥",FontSize=19,Foreground=(Brush)FindResource("HeartTone")};
        Actions.Children.Add(star);
        Actions.Children.Add(IconBtn("\uE74D","Delete   ·   Del",()=>DeleteMedia([a])));
        Actions.Children.Add(Btn("Move",()=>Manage([a]),"\uE8DE","","Move or copy  ·  M"));
        if(a.Movie)Actions.Children.Add(Btn("Make smaller",()=>Compress([a]),"\uE944","QuietAction"));
        Actions.Children.Add(IconBtn("\uE712","Details and more",DetailsMenu));
        Chips.Children.Clear();
        foreach(var tag in a.Data.Tags){
            var line=new DockPanel{LastChildFill=true};
            var remove=Btn("×",()=>ApplyTags([a],[tag],true),"","Flat","Remove tag “"+tag+"”");
            System.Windows.Automation.AutomationProperties.SetName(remove,"Remove tag "+tag);
            remove.Width=22;remove.Height=remove.MinHeight=22;remove.Margin=new(5,1,2,1);
            remove.FontSize=15;remove.Padding=new(0);remove.SetResourceReference(ForegroundProperty,"Accent");
            DockPanel.SetDock(remove,Dock.Right);line.Children.Add(remove);
            var icon=Symbol("\uE8EC","Accent");icon.Margin=new(8,0,7,0);line.Children.Add(icon);
            var title=Label(tag,12,"Accent",true);title.MaxWidth=210;title.ToolTip=tag;line.Children.Add(title);
            var chip=new Border{Child=line,CornerRadius=new(7),Margin=new(3,2,3,2),MinHeight=25};
            chip.SetResourceReference(Border.BackgroundProperty,"Tint");
            Chips.Children.Add(chip);
        }
        var add=Btn("Add tag",()=>TagFiles([a]),"\uE710","Flat","Add tags  ·  T");add.MinHeight=25;add.FontSize=12;add.Padding=new(6,2,6,2);add.SetResourceReference(ForegroundProperty,"Muted");Chips.Children.Add(add);
        FitStrip(true);
    }
    void DrawControls(){
        Transport.Children.Clear();RightBtns.Children.Clear();PhotoBtns.Children.Clear();
        Transport.Children.Add(IconBtn("\uE892","Previous  ·  Left",()=>ChooseItem(index-1)));
        bool motion=IsFilm||animation!=null;
        if(motion){play=Btn("",TogglePlay,"\uE768","PlayButton","Play or pause  ·  Space");Transport.Children.Add(play);}
        Transport.Children.Add(IconBtn("\uE893","Next  ·  Right",()=>ChooseItem(index+1)));
        Seek.Visibility=Vis(motion);PhotoBtns.Visibility=Vis(!motion);
        if(motion){
            times=Label("0:00 / 0:00",12.5,"Ink");times.Margin=new(5,0,3,0);Transport.Children.Add(times);
            rate=new ComboBox{ItemsSource=new[]{"0.25×","0.5×","0.75×","1×","1.25×","1.5×","2×","3×"},SelectedIndex=3,Width=72,FontSize=12};
            rate.SelectionChanged+=(_,_)=>{
                if(rate.SelectedIndex<0)return;
                float speed=new float[]{.25f,.5f,.75f,1,1.25f,1.5f,2,3}[rate.SelectedIndex];
                if(animation!=null)animation.Speed(speed);else player?.Rate(speed);
            };
            RightBtns.Children.Add(rate);
            loop=IconBtn("\uE8EE","Loop  ·  L",ToggleLoop);RightBtns.Children.Add(loop);MarkActive(loop,animation?.Repeat??cfg.Loop);
            if(animation!=null){
                RightBtns.Children.Add(Btn("Fit",()=>Magnify(0),"","Flat"));
            }else{
            var sound=Glyph("\uE767","Muted",15);sound.Margin=new(6,0,3,0);RightBtns.Children.Add(sound);
            var volume=new Slider{Minimum=0,Maximum=100,Width=68,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center,Value=cfg.Volume,ToolTip="Volume"};
            volume.ValueChanged+=(_,_)=>{cfg.Volume=(int)volume.Value;player?.Volume(cfg.Volume);};RightBtns.Children.Add(volume);
            }
        }else{
            PhotoBtns.Children.Add(IconBtn("\uE71F","Zoom out",()=>Magnify(.8)));
            PhotoBtns.Children.Add(Btn("Fit",()=>Magnify(0),"","Flat"));
            PhotoBtns.Children.Add(IconBtn("\uE8A3","Zoom in",()=>Magnify(1.25)));
            PhotoBtns.Children.Add(IconBtn("\uE7AD","Rotate clockwise",Rotate));
        }
        slideshow=IconBtn("\uE786","Slideshow  ·  S",Slideshow);RightBtns.Children.Add(slideshow);MarkActive(slideshow,sliding);
        RightBtns.Children.Add(IconBtn("\uE740","Fullscreen  ·  F11",Full));
    }
    void MarkActive(Button b,bool on)=>b.SetResourceReference(BackgroundProperty,on?"Tint":"Surface");
    void ToggleLoop(){
        if(animation!=null){animation.Repeat=!animation.Repeat;AnimationControls();return;}
        cfg.Loop=!cfg.Loop;MarkActive(loop,cfg.Loop);db.Save();
    }
    void Rotate(){if(current==null||IsFilm)return;current.Data.Rotation=(current.Data.Rotation+90)%360;TransformPhoto();db.Put(current);}
    void Slideshow(){sliding=!sliding;slideStart=DateTime.UtcNow;MarkActive(slideshow,sliding);if(sliding&&IsFilm&&player?.State==4)TogglePlay();Note(sliding?"Slideshow on. Press S to stop.":"Slideshow stopped.");}
    void TogglePlay(){
        if(animation!=null){animation.Toggle();AnimationControls();return;}
        if(!IsFilm||player==null)return;if(ended||player.State==6){current!.Data.Resume=0;Restart();}else player.Pause();
    }
    void Restart(){if(current==null||player==null)return;ended=false;player.Start(current.FileName,Film.Handle,0,cfg.Volume,false);}
    void OnTick(){
        if(closing||current==null||grid||busy)return;
        if(sliding&&!IsFilm&&IsActive&&(DateTime.UtcNow-slideStart).TotalSeconds>=cfg.SlideSeconds){ChooseItem(index+1,true);return;}
        if(animation!=null){AnimationControls();return;}
        if(!IsFilm||player?.Active!=true)return;
        int state=player.State;
        if(state==7){player.Stop();Film.Visibility=Visibility.Collapsed;MediaError.Text="VLC could not decode this file.";return;}
        if(state==6&&!ended){
            ended=true;Remember();
            if(sliding&&OwnedWindows.Count==0){ChooseItem(index+1,true);return;}
            if(cfg.Loop){Restart();return;}
        }
        if(pointB>pointA&&pointA>=0&&player.Time>=pointB)player.Time=pointA;
        if(!seeking){adjusting=true;Seek.Maximum=Math.Max(1,player.Length);Seek.Value=ended?Seek.Maximum:player.Time;adjusting=false;}
        times.Text=Clock((long)Seek.Value)+" / "+Clock(player.Length);
        if(!Equals(play.Tag,state)){play.Content=Glyph(state==3?"\uE769":"\uE768","OnPrimary");play.Tag=state;}
        if((DateTime.UtcNow-saveAt).TotalSeconds>12){Remember();saveAt=DateTime.UtcNow;}
    }
    void Full(){
        if(!fullscreen&&(grid||current==null))return;
        fullscreen=!fullscreen;
        if(fullscreen){originalState=WindowState;WindowState=WindowState.Normal;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowState=WindowState.Maximized;}
        else{WindowState=WindowState.Normal;WindowStyle=WindowStyle.SingleBorderWindow;ResizeMode=ResizeMode.CanResize;WindowState=originalState;}
        foreach(var el in new UIElement[]{Header,FilterLine,Footer,Rail,Details,TagBox,StripArea,StripGrip})el.Visibility=Vis(!fullscreen);
        if(!fullscreen)Dispatcher.InvokeAsync(()=>FitStrip(true),DispatcherPriority.Loaded);
        ApplySidebar();Watch.Margin=fullscreen?new(0):new(0,0,0,3);Body.Margin=fullscreen?new(0):new(14,0,21,0);
    }
    void Favorite(){if(current==null)return;current.Data.Favorite=!current.Data.Favorite;db.Put(current);DrawNav();Filter();}
    void KeyPressed(object sender,KeyEventArgs e){
        if(editingFile!=null){
            if(e.Key==Key.Escape){e.Handled=true;EndRename();}
            return;
        }
        if(e.Key==Key.Escape){if(!e.IsRepeat)e.Handled=Back();return;}
        if(!busy&&grid&&PageTotal>1&&Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.G){
            e.Handled=true;PageNumber.Focus();PageNumber.SelectAll();return;
        }
        if(TagList.IsKeyboardFocusWithin&&e.Key is Key.Space or Key.Up or Key.Down or Key.PageDown or Key.PageUp)return;
        if(busy||Keyboard.FocusedElement is TextBox||Keyboard.FocusedElement is ComboBox {IsDropDownOpen:true})return;
        if(RailGrip.IsKeyboardFocusWithin&&e.Key is Key.Left or Key.Right)return;
        if(grid&&e.Key is Key.PageUp or Key.PageDown){GoPage(page+(e.Key==Key.PageUp?-1:1));e.Handled=true;return;}
        if(Keyboard.Modifiers==ModifierKeys.Control){
            switch(e.Key){case Key.F:FindBox.Focus();FindBox.SelectAll();break;case Key.Z:UndoMove();break;case Key.O:AddFolder();break;case Key.A:if(!multi)SetLayout(true,true);selected.UnionWith(view.Select(a=>a.FileName));DrawGrid();break;default:return;}
            e.Handled=true;return;
        }
        if(e.Key==Key.F5){_=Rescan();return;}
        if(e.Key==Key.Delete&&!e.IsRepeat&&Targets().Count>0){e.Handled=true;DeleteMedia(Targets());return;}
        if(e.Key==Key.T&&Targets().Count>0){TagFiles(Targets());e.Handled=true;return;}
        if(current==null||grid)return;
        switch(e.Key){
            case Key.F2:BeginRename();break;
            case Key.Right:ChooseItem(index+1);break;case Key.Left:ChooseItem(index-1);break;
            case Key.Space:if(IsFilm||animation!=null)TogglePlay();else ChooseItem(index+1);break;
            case Key.F:Favorite();break;case Key.S:Slideshow();break;case Key.R:Rotate();break;
            case Key.Enter:case Key.F11:if(!e.IsRepeat)Full();break;case Key.M:Manage([current]);break;
            case Key.C:if(current.Movie)Compress([current]);break;
            case Key.L:if(IsFilm||animation!=null)ToggleLoop();break;
            case Key.OemPeriod:if(animation!=null){animation.Step();AnimationControls();}else if(IsFilm)player?.Step();break;
            case Key.A:if(IsFilm&&player!=null){pointA=player.Time;pointB=-1;Note("Loop starts at "+Clock(pointA)+". Press B to set the end.");}break;
            case Key.B:if(IsFilm&&player!=null){if(pointB>=0){pointA=pointB=-1;Note("A–B loop off");}else if(pointA>=0&&player.Time>pointA){pointB=player.Time;Note("Looping "+Clock(pointA)+" – "+Clock(pointB)+". Press B to stop.");}}break;
            case Key.K:Bookmark();break;case Key.P:Capture();break;
            default:
                int i=e.Key-Key.D1;if(i<0||i>=cfg.Quick.Count)return;
                var name=cfg.Quick[i];if(string.IsNullOrWhiteSpace(name))return;
                ApplyTags([current],[name],current.Data.Tags.Contains(name,CI));break;
        }
        e.Handled=true;
    }
}
