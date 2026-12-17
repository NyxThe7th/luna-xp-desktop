using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Globalization;
using System.Threading.Tasks;
using System.Reflection;
using Threading=System.Threading;
using Rect=System.Windows.Rect;
using Forms=System.Windows.Forms;
using F=System.Environment.SpecialFolder;
using W=System.Windows;
using Im=System.Windows.Controls.Image;
using H=System.Windows.HorizontalAlignment;
using V=System.Windows.VerticalAlignment;
using R=System.Windows.Controls.Orientation;

[assembly: AssemblyTitle("Windows XP")]
[assembly: AssemblyDescription("A local Windows XP style desktop companion for Display 1")]
[assembly: AssemblyVersion("1.8.0.0")]

static class WindowsXPEntry {
 [STAThread] static void Main(string[] args){
  if(args.Length>0&&args[0]=="--watchdog"){
   int pid;if(args.Length==2&&int.TryParse(args[1],out pid)&&pid>0)WatchParent(pid);
   return;
  }
  if(args.Contains("--test")||args.Contains("--bench")||args.Contains("--icons")){Ridge.RunDesktop(args);return;}
  // A second shortcut click during the splash must never create another desktop.
  using(var lease=new Threading.Mutex(false,"WindowsXP.Desktop")){
   bool owner=false;
   try{
    try{owner=lease.WaitOne(0);}catch(Threading.AbandonedMutexException){owner=true;}
    if(owner)Ridge.RunDesktop(args);else Ridge.ActivateDesktop();
   }finally{if(owner)lease.ReleaseMutex();}
  }
 }
 internal const string restoredName="WindowsXP.BarRestored",guardName="WindowsXP.BarWatchdog";
 internal static string ReadyName(int pid){return "WindowsXP.BarReady."+pid;}
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern Microsoft.Win32.SafeHandles.SafeWaitHandle OpenProcess(uint rights,bool inherit,int pid);
 sealed class ParentExit:Threading.WaitHandle {
  public ParentExit(int pid){
   SafeWaitHandle=OpenProcess(0x00100000,false,pid); // SYNCHRONIZE only
   if(SafeWaitHandle.IsInvalid)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
  }
 }
 static void WatchLog(string message){
  try{File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"WindowsXP.log"),
   DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+"  "+message+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 // This entry point never constructs a WPF application or installs exit hooks.
 static void WatchParent(int pid){
  try{

   using(var restored=Threading.EventWaitHandle.OpenExisting(restoredName))
   using(var ready=Threading.EventWaitHandle.OpenExisting(ReadyName(pid)))
   using(var parent=new ParentExit(pid))
   using(var guard=new Threading.Mutex(false,guardName)){
    try{if(!guard.WaitOne(0))return;}catch(Threading.AbandonedMutexException){}
    try{
     if(restored.WaitOne(0)||parent.WaitOne(0))return;
     // Idle-class threads can starve while the laptop is busy. Remain below normal
     // and block in the kernel without polling during ordinary desktop use.
     var tray=NativeBars.FindWindow("Shell_TrayWnd",null);
     var laptop=NativeBars.LaptopScreen(false);
     if(tray==IntPtr.Zero||laptop==null||NativeBars.MonitorFromWindow(tray,2)!=laptop.Handle)return;
     using(var self=Process.GetCurrentProcess())self.PriorityClass=ProcessPriorityClass.BelowNormal;
     ready.Set();
     if(Threading.WaitHandle.WaitAny(new Threading.WaitHandle[]{restored,parent})==0)return;
     // Restore the validated HWND before scanning for recreated bars. If the
     // panel or Explorer changed, the full check below resolves the new handles.
     if(NativeBars.FindWindow("Shell_TrayWnd",null)==tray&&NativeBars.MonitorFromWindow(tray,0)==laptop.Handle
       &&!NativeBars.IsWindowVisible(tray))NativeBars.ShowWindow(tray,5);
     for(int attempt=0;attempt<10;attempt++){
      if(NativeBars.RevealLaptopBars()){
       WatchLog("WATCHDOG restored native taskbar");
       WatchLog("NATIVE taskbar restored (watchdog)");
       return;
      }
      Threading.Thread.Sleep(80);
     }
     WatchLog("WATCHDOG could not verify the laptop taskbar, retry at startup");
    }finally{guard.ReleaseMutex();}
   }
  }catch(Threading.WaitHandleCannotBeOpenedException){/* No live request. */}
  catch(Exception ex){WatchLog("WATCHDOG unavailable "+ex.GetType().Name);}
 }
}

 [StructLayout(LayoutKind.Sequential)]struct Side{public int left,top,right,bottom;}
 class PanelInfo{public System.Drawing.Rectangle Bounds,WorkingArea;public IntPtr Handle;public string DeviceName;public int Dpi;}
// Shared Win32 recovery path. No Window, WPF resources or DPI query on parent exit.
static class NativeBars {
 [DllImport("user32.dll")]internal static extern bool EnumWindows(WindowCallback callback,IntPtr data);
 [DllImport("user32.dll")]internal static extern bool IsWindowVisible(IntPtr w);
 [DllImport("user32.dll")]internal static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
 [DllImport("user32.dll")]internal static extern IntPtr MonitorFromWindow(IntPtr w,int flags);
 [DllImport("user32.dll")]internal static extern bool ShowWindow(IntPtr w,int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern IntPtr FindWindow(string c,string t);
 internal static string ClassOf(IntPtr w){var b=new StringBuilder(128);GetClassName(w,b,128);return b.ToString();}
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]internal static extern int GetClassName(IntPtr w,StringBuilder name,int limit);
 internal delegate bool WindowCallback(IntPtr win,IntPtr ctx);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct DisplayDevice{public int cb;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string desc;public int flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string id;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string key;}
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool EnumDisplayDevices(string name,int index,ref DisplayDevice device,int flags);
 // Live monitor data (physical pixels under PerMonitorV2). Forms.Screen caches geometry until its own change event arrives, which can be stale mid-rearrangement.

 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct MonitorInfoEx{public int cb;public Side monitor,work;public int flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string device;}
 delegate bool MonitorCallback(IntPtr mon,IntPtr dc,ref Side r,IntPtr data);
 [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorCallback cb,IntPtr data);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr mon,ref MonitorInfoEx info);
 [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr mon,int type,out uint x,out uint y);
 static System.Drawing.Rectangle Rc(Side s){return System.Drawing.Rectangle.FromLTRB(s.left,s.top,s.right,s.bottom);}
 internal static PanelInfo LaptopScreen(bool dpiNeeded=true){
  PanelInfo found=null;
  MonitorCallback each=(IntPtr mon,IntPtr dc,ref Side r,IntPtr data)=>{
   var mi=new MonitorInfoEx();mi.cb=Marshal.SizeOf(typeof(MonitorInfoEx));
   if(!GetMonitorInfo(mon,ref mi))return true;
   for(int n=0;n<12;n++){
    DisplayDevice d=new DisplayDevice();d.cb=Marshal.SizeOf(d);
    if(!EnumDisplayDevices(mi.device,n,ref d,0))break;
    if(d.id!=null&&d.id.IndexOf("CMN15F5",StringComparison.OrdinalIgnoreCase)>=0&&(d.flags&1)==1){
     uint dx,dy;int dpi=dpiNeeded&&GetDpiForMonitor(mon,0,out dx,out dy)==0?(int)dx:96;
     found=new PanelInfo{Bounds=Rc(mi.monitor),WorkingArea=Rc(mi.work),Handle=mon,DeviceName=mi.device,Dpi=dpi};return false;
    }
   }
   return true;
  };
  EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,each,IntPtr.Zero);GC.KeepAlive(each);
  return found;
 }
 // Only the laptop's Explorer windows are ours to restore. A second display may
 // intentionally have a hidden taskbar. Never change that display's visibility.
 internal static bool RevealLaptopBars(IntPtr owned=default(IntPtr)){
  var panel=LaptopScreen(false);if(panel==null)return false;
  bool found=false,ok=true;
  // Release the known primary bar immediately on a normal switch. Only recovery
  // needs a scan for additional or recreated Explorer windows.
  var primary=FindWindow("Shell_TrayWnd",null);
  if(primary!=IntPtr.Zero&&MonitorFromWindow(primary,2)==panel.Handle){
   if(!IsWindowVisible(primary))ShowWindow(primary,5);
   found=true;ok=IsWindowVisible(primary);
   if(primary==owned)return ok;
  }
  WindowCallback each=(w,unused)=>{
   if(w==primary)return true;
   string cls=ClassOf(w);
   if((cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd")&&MonitorFromWindow(w,2)==panel.Handle){
    found=true;
    if(!IsWindowVisible(w))ShowWindow(w,5); // SW_SHOW
    if(!IsWindowVisible(w))ok=false;
   }
   return true;
  };
  return EnumWindows(each,IntPtr.Zero)&&found&&ok;
 }
}

class Ridge:Window {
 const string Credit="Made by NyxThe7th with Claude, Codex and Gemini";
 const string Home="My Computer";
 static string root=AppDomain.CurrentDomain.BaseDirectory;
 static string Here(string file){return Path.Combine(root,file);}
 static string Special(F dir){return Environment.GetFolderPath(dir);}
 static string docs=Special(F.MyDocuments),desktop=Special(F.DesktopDirectory),pictures=Special(F.MyPictures),music=Special(F.MyMusic);
 static string Tahoma="Tahoma",Trebuchet="Trebuchet MS";
 static readonly Dictionary<string,Brush> paints=new Dictionary<string,Brush>();
 static Brush B(string hex){Brush saved;if(paints.TryGetValue(hex,out saved))return saved;var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));b.Freeze();paints[hex]=b;return b;}
 static LinearGradientBrush Horiz(params string[] vals){var g=G(vals).Clone();g.StartPoint=new Point(0,.5);g.EndPoint=new Point(1,.5);g.Freeze();return g;}
 static LinearGradientBrush G(params string[] vals){
  LinearGradientBrush b=new LinearGradientBrush(); b.StartPoint=new Point(0,0);b.EndPoint=new Point(0,1);
  for(int i=0;i<vals.Length;i++){string[] kv=vals[i].Split(':');b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#"+kv[0]),kv.Length==2?double.Parse(kv[1],CultureInfo.InvariantCulture):i/(double)(vals.Length-1)));}
  b.Freeze();return b;
 }
 static Brush paper=B("ECE9D8"), ink=B("0A246A"), select=B("316AC5"), white=Brushes.White, clear=Brushes.Transparent;
 static Brush glass=G("0997FF:0","0053EE:0.08","0050EE:0.40","0066FF:0.88","0066FF:0.93","005BFF:0.95","003DD7:0.96","003DD7:1");
 static Brush taskblue=G("1F2F86:0","3165C4:0.03","3682E5:0.06","4490E6:0.10","3883E5:0.12","2B71E0:0.15","2663DA:0.18","235BD6:0.20","2258D5:0.23","2157D6:0.38","245DDB:0.54","2562DF:0.86","245FDC:0.89","2158D4:0.92","1D4EC0:0.95","1941A5:0.98");
 static DropShadowEffect Shadow(double d,double blur,double opacity){return new DropShadowEffect{BlurRadius=blur,ShadowDepth=d,Direction=315,Color=Colors.Black,Opacity=opacity};}
 static BitmapSource[] icons=new BitmapSource[16];
 static BitmapSource Premultiplied(BitmapSource src){
  if(src.Format==PixelFormats.Pbgra32)return src;
  var converted=new FormatConvertedBitmap(src,PixelFormats.Pbgra32,null,0);converted.Freeze();return converted;
 }
 static BitmapSource LoadPng(string filename) {
  var i=new BitmapImage();i.BeginInit();if(filename=="Bliss.png")i.DecodePixelWidth=1920;i.CacheOption=BitmapCacheOption.OnLoad;i.UriSource=new Uri(Here(filename));i.EndInit();i.Freeze();return filename=="Bliss.png"?i:Premultiplied(i);
 }
 static readonly Dictionary<string,BitmapSource> artCache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
 // Wallpaper: Bliss.png (owner's own copy, not shipped), else Wallpaper.png, else a drawn XP sky-and-hill gradient.
 static Brush WallBrush(Rect? view){
  foreach(var n in new[]{"Bliss.png","Wallpaper.png"})if(File.Exists(Here(n))){var ib=new ImageBrush(LoadPng(n)){Stretch=view.HasValue?Stretch.Fill:Stretch.UniformToFill};if(view.HasValue)ib.Viewbox=view.Value;return ib;}
  var g=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
  if(!view.HasValue){g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#2F6FD6"),0));g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#9CC6F5"),.58));}
  g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#6FAE3C"),view.HasValue?0:.6));g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#3E7D1E"),1));
  return g;
 }
 static BitmapSource TryArtPng(string name){
  BitmapSource cached;
  if(artCache.TryGetValue(name,out cached))return cached;
  string p=Here(Path.Combine("Art",name));
  if(!File.Exists(p)){artCache[name]=null;return null;}
  try{
   var i=new BitmapImage();i.BeginInit();i.CacheOption=BitmapCacheOption.OnLoad;i.UriSource=new Uri(p);i.EndInit();i.Freeze();
   var image=Premultiplied(i);artCache[name]=image;return image;
  }catch{artCache[name]=null;return null;}
 }
 static int uiDpi=120;
 static readonly int[] iconPixels={16,20,24,30,32,40,48,60};
 static readonly Dictionary<string,List<int>> variants=new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
 static void IndexArt(){
  variants.Clear();
  foreach(string file in Directory.GetFiles(Here("Art"),"*.png")){
   var stem=Path.GetFileNameWithoutExtension(file);int dash=stem.LastIndexOf('-'),width;
   if(dash<0||!int.TryParse(stem.Substring(dash+1),out width)||width<8||width>256)continue;
   string key=stem.Substring(0,dash);List<int> choices;
   if(!variants.TryGetValue(key,out choices))variants[key]=choices=new List<int>();
   choices.Add(width);
  }
 }
 static int Physical(double dip){return (int)Math.Round(dip*uiDpi/96.0,MidpointRounding.AwayFromZero);}
 static BitmapSource SizedArt(string name,double dip,bool fallback=true){
  int px=Physical(dip);List<int> widths;
  var basic=fallback?TryArtPng(name+".png"):null;
  if(!variants.TryGetValue(name,out widths))return basic;
  int best=widths.OrderBy(x=>Math.Abs(x-px)).ThenByDescending(x=>x).First();
  if(basic!=null&&Math.Abs(basic.PixelWidth-px)<Math.Abs(best-px))return basic;
  return TryArtPng(name+"-"+best+".png")??basic;
 }
 static void AlignUI(FrameworkElement host){
  host.SnapsToDevicePixels=true;host.UseLayoutRounding=true;
  RenderOptions.SetBitmapScalingMode(host,BitmapScalingMode.HighQuality);
  TextOptions.SetTextFormattingMode(host,TextFormattingMode.Display);
  TextOptions.SetTextRenderingMode(host,TextRenderingMode.Grayscale);
 }
 static void RoundTop(FrameworkElement host,double radius){
  AlignUI(host);
  // The white corner PNGs supply coverage only. Limit the mask to the title
  // strip, so moving a window never composites a full-sized translucent pane.
  var left=SizedArt("Corner-Top-Left",8,false);
  var right=SizedArt("Corner-Top-Right",8,false);
  double scale=uiDpi/96.0;
  host.SizeChanged+=(sender,args)=>{
   double w=args.NewSize.Width,h=args.NewSize.Height,r=Math.Min(radius,Math.Min(h,w/2));
   if(r<=0)return;
   if(left!=null&&right!=null&&w>=16&&h>=8){
    // Snap the mask joins to physical pixels. Extend the opaque fill under
    // the last pixel of each corner to prevent a translucent seam at 125%.
    r=Math.Round(r*scale)/scale;
    double inset=8-r,join=r-1/scale;
    var drawing=new DrawingGroup();
    using(var dc=drawing.Open()){
     dc.DrawRectangle(Brushes.White,null,new Rect(join,0,w-2*join,r));
     dc.DrawRectangle(Brushes.White,null,new Rect(0,join,w,h-join));
     dc.DrawImage(left,new Rect(-inset,-inset,8,8));
     dc.DrawImage(right,new Rect(w-r,-inset,8,8));
    }
    var mask=new DrawingBrush(drawing){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,w,h),Stretch=Stretch.Fill};
    mask.Freeze();host.OpacityMask=mask;return;
   }
   var g=new StreamGeometry();
   using(var ctx=g.Open()){
    ctx.BeginFigure(new Point(0,h),true,true);
    ctx.LineTo(new Point(0,r),true,false);
    ctx.ArcTo(new Point(r,0),new Size(r,r),0,false,SweepDirection.Clockwise,true,true);
    ctx.LineTo(new Point(w-r,0),true,false);
    ctx.ArcTo(new Point(w,r),new Size(r,r),0,false,SweepDirection.Clockwise,true,true);
    ctx.LineTo(new Point(w,h),true,false);
   }
   g.Freeze();host.Clip=g;
  };
 }
 static Brush ArtBrush(string name,Brush fallback){
  var img=TryArtPng(name);
  if(img==null)return fallback;
  var b=new ImageBrush(img){Stretch=Stretch.Fill};b.Freeze();return b;
 }
 static ImageBrush SliceBrush(BitmapSource src,double x,double y,double w,double h){
  var b=new ImageBrush(src){Viewbox=new Rect(x,y,w,h),ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.Fill};
  b.Freeze();return b;
 }
 static Grid NineSliceLayer(BitmapSource src,int corner){
  double w=src.PixelWidth>0?src.PixelWidth:160,h=src.PixelHeight>0?src.PixelHeight:24;
  double cx=Math.Min(0.45,corner/w),cy=Math.Min(0.45,corner/h);
  double[] xs={0,cx,1.0-cx,1.0},ys={0,cy,1.0-cy,1.0};
  var g=new Grid{IsHitTestVisible=false};
  RenderOptions.SetBitmapScalingMode(g,BitmapScalingMode.HighQuality);
  g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(corner)});
  g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
  g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(corner)});
  g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(corner)});
  g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
  g.RowDefinitions.Add(new RowDefinition{Height=new GridLength(corner)});
  for(int r=0;r<3;r++)for(int c=0;c<3;c++){
   var cell=new Border{Background=SliceBrush(src,xs[c],ys[r],xs[c+1]-xs[c],ys[r+1]-ys[r])};
   Grid.SetRow(cell,r);Grid.SetColumn(cell,c);g.Children.Add(cell);
  }
  return g;
 }
 static Border MakeTaskButton(UIElement content,bool active,Thickness pad){
  var host=new Grid();
  var bgHost=new Grid{IsHitTestVisible=false};
  host.Children.Add(bgHost);
  var inner=new Border{Child=content,Padding=pad};
  host.Children.Add(inner);
  var b=new Border{Child=host,Height=27,CornerRadius=new CornerRadius(3),SnapsToDevicePixels=true};
  UpdateTaskButton(b,active);
  return b;
 }
 static void UpdateTaskButton(Border b,bool active){
  if(b==null)return;
  var host=b.Child as Grid;
  var src=TryArtPng(active?"Task-Button-Active.png":"Task-Button.png");
  if(host!=null&&host.Children.Count>=1){
   var bgHost=host.Children[0] as Grid;
   if(bgHost!=null){
    bgHost.Children.Clear();
    if(src!=null){
     bgHost.Children.Add(NineSliceLayer(src,3));
     b.Background=clear;b.BorderThickness=new Thickness(0);return;
    }
   }
  }
  b.BorderBrush=active?B("0C3CAC"):B("1857C7");
  b.BorderThickness=new Thickness(1);
  b.Background=active?G("1A47A0:0","1E52B7:0.12","1E52B7:1"):G("5C98F6:0","3C81F3:0.10","3C81F3:0.88","2F6BD8:1");
 }
 static readonly Dictionary<int,BitmapSource> smallArt=new Dictionary<int,BitmapSource>();
 static string IconFile(int i,int px){return "Icons/"+i.ToString("00")+"-"+px+".png";}
 static BitmapSource GetArt(int n,int size){
   int target=Physical(size),px=16;
   foreach(var s in iconPixels)if(Math.Abs(s-target)<=Math.Abs(px-target))px=s;
   BitmapSource v;int key=n*100+px;
   if(!smallArt.TryGetValue(key,out v)){v=LoadPng(IconFile(n,px));smallArt[key]=v;}return v;
 }
 static void Art(){var screen=LaptopScreen();uiDpi=testing?120:(screen==null?96:screen.Dpi);IndexArt();for(int i=0;i<16;i++)icons[i]=GetArt(i,18);}
 static void ExportIcons(){
  Directory.CreateDirectory(Here("Icons"));
  var a=LoadPng("Luna-Icons.png");int[] xx={0,318,622,937,1254}, yy={0,325,626,938,1254};
  for (int i=0;i<16;i++){
   int x=i%4,y=i/4; int l=xx[x]*a.PixelWidth/1254,t=yy[y]*a.PixelHeight/1254;
   var im=new CroppedBitmap(a,new Int32Rect(l,t,xx[x+1]*a.PixelWidth/1254-l,yy[y+1]*a.PixelHeight/1254-t));im.Freeze();
   foreach(int px in new[]{16,20,24,30,32,40,48,60}){
    var visual=new DrawingVisual();RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
    using(var context=visual.RenderOpen()){context.DrawImage(im,new Rect(0,0,px,px));}
    var frame=new RenderTargetBitmap(px,px,96,96,PixelFormats.Pbgra32);frame.Render(visual);
    var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(frame));using(var file=File.Create(Here(IconFile(i,px))))enc.Save(file);
   }
  }
 }
 static Im ArtIcon(int n,int size){var im=new Im{Source=GetArt(n,size),Width=size,Height=size,Stretch=Stretch.Uniform};RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);return im;}
 static TextBlock T(string s,double size,Brush b,bool bold=false){
  return new TextBlock{Text=s,TextWrapping=TextWrapping.NoWrap,FontFamily=new FontFamily(Tahoma),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,FontSize=size,Foreground=b,VerticalAlignment=V.Center,TextTrimming=TextTrimming.CharacterEllipsis};
 }
 static StackPanel Line(){return new StackPanel{Orientation=R.Horizontal,VerticalAlignment=V.Center};}
 static Border Box(UIElement el,Brush bg,double pad=0){return new Border{Child=el,Background=bg,Padding=new Thickness(pad)};}
 static void DockIt(DockPanel p,UIElement v,Dock side){DockPanel.SetDock(v,side);p.Children.Add(v);}
 static ControlTemplate tpl;
 static Button Cmd(FrameworkElement visual,string label,Action act,bool twice=false){
  if(tpl==null)tpl=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Grid Background='Transparent'><ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Stretch'/><Border Name='focus' IsHitTestVisible='False' BorderThickness='1' CornerRadius='2' Margin='1'/></Grid><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='focus' Property='BorderBrush' Value='#FFEF8B19'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='focus' Property='Background' Value='#33002F6F'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
  var b=new Button{Template=tpl,Content=visual,ToolTip=label,Focusable=true,FocusVisualStyle=null,Padding=new Thickness(0),Margin=new Thickness(0)};
  System.Windows.Automation.AutomationProperties.SetName(b,label);
  bool mouse=false;
  if(twice){b.PreviewMouseLeftButtonDown+=(s,e)=>{mouse=e.ClickCount<2;};b.PreviewKeyDown+=(s,e)=>mouse=false;}
  b.Click+=(s,e)=>{e.Handled=true;if(!mouse)act();mouse=false;};
  return b;
 }
 static void Click(UIElement el,Action a){
  el.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;el.CaptureMouse();};
  el.MouseLeftButtonUp+=(s,e)=>{if(el.IsMouseCaptured){el.ReleaseMouseCapture();e.Handled=true;if(el.IsMouseOver)a();}};
 }
 static Border Link(string title,int idx,Action fn,bool bold=false,int sz=22,Brush color=null,string note=null){
  var p=new DockPanel{LastChildFill=true};
  if(idx>=0){var im=ArtIcon(idx,sz);im.Margin=new Thickness(0,0,6,0); DockIt(p,im,Dock.Left);}
  var stack=new StackPanel{VerticalAlignment=V.Center};
  var txt=T(title,11,color??Brushes.Black,bold);stack.Children.Add(txt);
  TextBlock sub=null;
  if(note!=null){sub=T(note,10.7,B("777777"));stack.Children.Add(sub);}
  p.Children.Add(stack);
  var item=Box(p,clear);item.Padding=new Thickness(5,2,4,2);item.MinHeight=22;item.Focusable=true;item.ToolTip=title;if(title.StartsWith("Set Program Access")||title.StartsWith("Add or remove")||title.StartsWith("View system")){txt.TextWrapping=TextWrapping.Wrap;txt.TextTrimming=TextTrimming.None;}
  Action<bool> on=v=>{item.Background=v?select:clear;txt.Foreground=v?white:(color??Brushes.Black);if(sub!=null)sub.Foreground=v?white:B("777777");};
  item.MouseEnter+=(s,e)=>on(true);item.MouseLeave+=(s,e)=>on(false);item.GotKeyboardFocus+=(s,e)=>on(true);item.LostKeyboardFocus+=(s,e)=>on(false);
  item.KeyDown+=(s,e)=>{if(e.Key==Key.Enter||e.Key==Key.Space){e.Handled=true;fn();}};
  System.Windows.Automation.AutomationProperties.SetName(item,title);
  Click(item,fn);return item;
 }
 // Real icon for any shell item (an installed app's AUMID under shell:AppsFolder, or a file path), as Windows draws it.
 static readonly Dictionary<string,ImageSource> iconCache=new Dictionary<string,ImageSource>();
 static ImageSource AppIcon(string parsingName,int size){
  string key=parsingName+"|"+Physical(size);ImageSource hit;if(iconCache.TryGetValue(key,out hit))return hit;ImageSource result=null;
  try{IShellItemImageFactory f;SHCreateItemFromParsingName(parsingName,IntPtr.Zero,typeof(IShellItemImageFactory).GUID,out f);
   IntPtr hb;int px=Physical(size);
   if(f.GetImage(new SZ{cx=px,cy=px},0x0,out hb)==0&&hb!=IntPtr.Zero){
    try{var bm=new BITMAPINFO_BM();GetObject(hb,Marshal.SizeOf(typeof(BITMAPINFO_BM)),ref bm);
     if(bm.bmBits!=IntPtr.Zero&&bm.bmBitsPixel==32){int stride=bm.bmWidthBytes;var bytes=new byte[stride*bm.bmHeight];Marshal.Copy(bm.bmBits,bytes,0,bytes.Length);
      // Shell providers return both straight and premultiplied BGRA. Transparent
      // pixels must carry no colour and coverage must be applied exactly once.
      bool straight=false;
      for(int j=0;j<bytes.Length;j+=4){
       byte a=bytes[j+3];
       if(a==0)bytes[j]=bytes[j+1]=bytes[j+2]=0;
       else if(bytes[j]>a||bytes[j+1]>a||bytes[j+2]>a)straight=true;
      }
      var src=Premultiplied(BitmapSource.Create(bm.bmWidth,bm.bmHeight,96,96,straight?PixelFormats.Bgra32:PixelFormats.Pbgra32,null,bytes,stride));
      var flip=new TransformedBitmap(src,new ScaleTransform(1,-1));flip.Freeze();result=flip;}
     else{var src=System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hb,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());src.Freeze();result=src;}}
    finally{DeleteObject(hb);}}
   Marshal.ReleaseComObject(f);}catch{}
  iconCache[key]=result;return result;
 }
 static ImageSource pinballIcon;
 static ImageSource PinballIcon(){
  if(pinballIcon!=null)return pinballIcon;var g=new DrawingGroup();
  var bg=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#8E4BE0"),(Color)ColorConverter.ConvertFromString("#3A0F6E"),90);
  g.Children.Add(new GeometryDrawing(bg,new Pen(B("2A0850"),1),new RectangleGeometry(new Rect(1,1,30,30),5,5)));
  g.Children.Add(new GeometryDrawing(Brushes.White,null,new EllipseGeometry(new Point(8,7),1,1)));g.Children.Add(new GeometryDrawing(Brushes.White,null,new EllipseGeometry(new Point(25,10),.8,.8)));
  var flip=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#FF8A6E"),(Color)ColorConverter.ConvertFromString("#C8261A"),90);
  g.Children.Add(new GeometryDrawing(flip,new Pen(B("7A1208"),.8),Geometry.Parse("M5,24 L15,27.5 L15,29.5 L4.5,26.5 Z")));
  g.Children.Add(new GeometryDrawing(flip,new Pen(B("7A1208"),.8),Geometry.Parse("M27,24 L17,27.5 L17,29.5 L27.5,26.5 Z")));
  var ball=new RadialGradientBrush{GradientOrigin=new Point(.35,.3)};ball.GradientStops.Add(new GradientStop(Colors.White,0));ball.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#7A8494"),1));
  g.Children.Add(new GeometryDrawing(ball,new Pen(B("3B4252"),.6),new EllipseGeometry(new Point(17,14),6,6)));
  var di=new DrawingImage(g);di.Freeze();pinballIcon=di;return di;
 }
 static ImageSource solIcon;
 static ImageSource SolitaireIcon(){
  if(solIcon!=null)return solIcon;var g=new DrawingGroup();
  var back=new LinearGradientBrush(Color.FromRgb(0x2A,0x3F,0xB8),Color.FromRgb(0x14,0x1E,0x6E),60);
  g.Children.Add(new GeometryDrawing(back,new Pen(B("0E1650"),1),new RectangleGeometry(new Rect(3,2,18,25),2.5,2.5)));
  g.Children.Add(new GeometryDrawing(B("FFC24A"),null,new EllipseGeometry(new Point(15,8),2,2)));
  g.Children.Add(new GeometryDrawing(Brushes.White,new Pen(B("555555"),1),new RectangleGeometry(new Rect(11,6,18,25),2.5,2.5)));
  var spade=Geometry.Parse("M20,11 C17,15 14,17 14,20 C14,22.5 17,23.5 19,21.5 L18,26 L22,26 L21,21.5 C23,23.5 26,22.5 26,20 C26,17 23,15 20,11 Z");
  g.Children.Add(new GeometryDrawing(B("111111"),null,spade));
  var di=new DrawingImage(g);di.Freeze();solIcon=di;return di;
 }
 static Im IconIm(ImageSource src,int size){var im=new Im{Source=src,Width=size,Height=size,Stretch=Stretch.Uniform};RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);return im;}
 // A Start menu / search row with a real app icon instead of an Art index.
 static Border IconLink(string title,ImageSource icon,int fallback,Action fn,int sz,string note=null,bool bold=false){
  var b=Link(title,icon==null?fallback:-1,fn,bold,sz,null,note);
  if(icon!=null){var p=b.Child as DockPanel;if(p!=null){var im=IconIm(icon,sz);im.Margin=new Thickness(0,0,6,0);DockPanel.SetDock(im,Dock.Left);p.Children.Insert(0,im);}}
  return b;
 }
 static Border Rule(){var b=Box(null,G("C4CCDA","FFFFFF"));b.Height=2;b.Margin=new Thickness(4,3,4,3);return b;}
 static MenuItem MI(string text,Action fn=null,int idx=-1){
  var it=new MenuItem{Header=text,FontFamily=new FontFamily(Tahoma),FontSize=11};
  if(idx>=0)it.Icon=ArtIcon(idx,17);if(fn!=null)it.Click+=(s,e)=>{e.Handled=true;fn();};return it;
 }
 static Button Glyph(string text,string tip,Action go,bool red=false,string kind=null){
  if(kind!=null){
   var norm=SizedArt(kind+"-Normal",21);
   if(norm!=null){
    var hov=SizedArt(kind+"-Hover",21)??norm;
    var prs=SizedArt(kind+"-Pressed",21)??hov;
    var im=new Im{Source=norm,Width=21,Height=21,Stretch=Stretch.Fill};
    RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);
    var wrap=Box(im,clear);wrap.Width=21;wrap.Height=21;wrap.ToolTip=tip;wrap.Margin=new Thickness(2,0,0,0);
    var btn=Cmd(wrap,tip,go);
    Action sync=()=>{im.Source=!btn.IsVisible?norm:(btn.IsPressed?prs:(btn.IsMouseOver?hov:norm));};
    btn.MouseEnter+=(s,e)=>sync();
    btn.MouseLeave+=(s,e)=>sync();
    btn.PreviewMouseLeftButtonDown+=(s,e)=>im.Source=prs;
    btn.PreviewMouseLeftButtonUp+=(s,e)=>sync();
    btn.LostMouseCapture+=(s,e)=>sync();
    btn.IsVisibleChanged+=(s,e)=>sync();
    return btn;
   }
  }
  var txt=T(text,15,white,true);txt.FontFamily=new FontFamily("Arial");txt.HorizontalAlignment=H.Center;
  var a=red?G("FFB99B","EC6A48","D9340A","F35428"):G("9ABFFF","568FFF","135BF5","3A7CFB");
  var el=Box(txt,a);el.BorderBrush=white;el.BorderThickness=new Thickness(1);el.CornerRadius=new CornerRadius(3);
  el.Width=21;el.Height=21;el.ToolTip=tip;el.Margin=new Thickness(2,0,0,0);el.MouseEnter+=(s,e)=>el.Opacity=.8;el.MouseLeave+=(s,e)=>el.Opacity=1;return Cmd(el,tip,go);
 }
 static Button BarTool(FrameworkElement content,string tip,Action go){
  var el=Box(content,clear);el.CornerRadius=new CornerRadius(3);el.Padding=new Thickness(4,2,4,2);el.ToolTip=tip;
  el.MouseEnter+=(s,e)=>el.Background=B("C9DCF5");el.MouseLeave+=(s,e)=>el.Background=clear;return Cmd(el,tip,go);
 }
 static FrameworkElement Arrow(string txt,string color,int size=22){
  var t=T(txt,size*.7,white,true);t.HorizontalAlignment=H.Center;t.FontFamily=new FontFamily("Arial");
  var el=Box(t,G("DFFFE4",color,color));el.CornerRadius=new CornerRadius(size/2);el.Width=size;el.Height=size;el.BorderThickness=new Thickness(1);el.BorderBrush=B(color);return el;
 }
 static FrameworkElement Flag(){
  var logo=TryArtPng("Start-Logo-22.png")??TryArtPng("Start-Logo.png");
#if GITHUB_BUILD
  // Public build: no Microsoft-style flag. Without logo art, show a neutral glossy orb instead.
  if(logo==null)return new Border{Width=18,Height=18,CornerRadius=new CornerRadius(9),Margin=new Thickness(0,0,5,0),VerticalAlignment=V.Center,
   BorderBrush=Brushes.White,BorderThickness=new Thickness(1.5),Background=new RadialGradientBrush((Color)ColorConverter.ConvertFromString("#FFF6B0"),(Color)ColorConverter.ConvertFromString("#F08A1C")){GradientOrigin=new Point(.35,.3)}};
#endif
  if(logo!=null){
   var im=new Im{Source=logo,Width=22,Height=22,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,3,0)};
   RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);
   return im;
  }
  var canvas=new Canvas{Width=23,Height=22,Margin=new Thickness(0,0,3,0)};
  string[] colors={"F4471B","80CC11","168BEC","FFCF0D"};
  for(int i=0;i<4;i++){
   bool left=i%2==0;var v=new System.Windows.Shapes.Path{Fill=G("FFFCD7:0",colors[i]+":0.35",colors[i]+":1"),Data=Geometry.Parse(left?"M1,3 Q5,0 10,2 L9,11 Q4,9 0,12Z":"M11,2 Q16,5 21,2 L20,11 Q15,14 10,11Z")};
   Canvas.SetTop(v,i/2*9.8-1);Canvas.SetLeft(v,i/2*-1);canvas.Children.Add(v);
  }
  canvas.Effect=Shadow(1,1,.55);return canvas;
 }
 Grid stage=new Grid();Canvas desk=new Canvas(); Border panel, start, startButton, task, pane; TextBlock title,taskText,info,time; Im titleIcon,taskIcon,locationIcon; TextBox address; StackPanel strip; ScrollViewer view; DockPanel body;
 bool zoom=false,folders=false,first=true;int mode=0;string loc=Home;List<string> places=new List<string>();int pos=-1;int revision=0;
 Size normal; Point normalPos; string selected=""; string appTitle="Windows XP";
 Button startKey,taskKey;Border programsKey;ContextMenu programPopup;DispatcherTimer timer=new DispatcherTimer(); StackPanel startLeft;
 static string UserName(){return Environment.UserName;}
 void OpenExternal(string file,string args=""){
  HideStart();if(paused||!Laptop())return;ResizeDesk();
  try{Process.Start(new ProcessStartInfo(file,args){UseShellExecute=true});RequestFit();}catch(Exception ex){Log("OPEN failed "+ex.GetType().Name);Front();panel.Visibility=Visibility.Visible;taskKey.Visibility=Visibility.Visible;info.Text="Couldn't open that item: "+ex.Message;}
 }
 void Place(string shell){OpenExternal(Path.Combine(Special(F.Windows),"explorer.exe"),shell);}
 void Dir(string path){if(Directory.Exists(path))Nav(path);else Place("shell:Personal");}
 void Win(string name){OpenExternal(Path.Combine(Environment.SystemDirectory,name));}
 void Q(string uri){OpenExternal(uri);}
 void Browser(){Q("https://www.google.com/");}
 Grid exitAsk;Button exitNo;
 void ConfirmExit(){
  HideStart();if(paused)return;if(!testing)Front();
  if(exitAsk==null){
   exitAsk=new Grid{Background=B("55000000")};
   var box=new DockPanel{Width=330,Background=paper};
   var heading=T("Exit Windows XP",12.5,white,true);heading.FontFamily=new FontFamily(Trebuchet);var head=Box(heading,glass,6);DockIt(box,head,Dock.Top);
   var buttons=new StackPanel{Orientation=R.Horizontal,HorizontalAlignment=H.Right,Margin=new Thickness(10,0,10,10)};
   var yes=new Button{Content="_Yes",Width=75,Height=23,Margin=new Thickness(0,0,6,0)};yes.Click+=(s,e)=>Close();
   exitNo=new Button{Content="_No",Width=75,Height=23,IsCancel=true};exitNo.Click+=(s,e)=>CancelExit();
   buttons.Children.Add(yes);buttons.Children.Add(exitNo);DockIt(box,buttons,Dock.Bottom);
   var msg=T("Exit Windows XP and return to Windows?",11,Brushes.Black);msg.Margin=new Thickness(14,16,14,16);msg.TextWrapping=TextWrapping.Wrap;box.Children.Add(msg);
   var frame=new Border{Child=box,BorderBrush=B("0054E3"),BorderThickness=new Thickness(3,0,3,3),HorizontalAlignment=H.Center,VerticalAlignment=V.Center,Effect=Shadow(3,8,.5)};
   exitAsk.Children.Add(frame);KeyboardNavigation.SetTabNavigation(exitAsk,KeyboardNavigationMode.Cycle);stage.Children.Add(exitAsk);
  }
  exitAsk.Visibility=Visibility.Visible;exitNo.Focus();
 }
 // XP "Log Off Windows" dialog: Switch User locks the PC (Windows' own switch-user screen); Log Off signs out of Windows.
 Grid logAsk;Button logCancel;
 void LogOff(){
  HideStart();if(paused)return;if(!testing)Front();
  if(logAsk==null){
   logAsk=new Grid{Background=B("66000000")};
   var box=new DockPanel{Width=312};
   var top=new DockPanel{Height=46,Background=B("00309C")};var tt=T("Log Off Windows",15,white,false);tt.FontFamily=new FontFamily(Trebuchet);tt.Margin=new Thickness(12,0,0,0);tt.VerticalAlignment=V.Center;DockIt(top,new Border{Child=Flag(),Width=30,Height=30,Margin=new Thickness(0,0,10,0)},Dock.Right);top.Children.Add(tt);DockIt(box,top,Dock.Top);
   var bottom=new DockPanel{Height=46,Background=B("00309C")};logCancel=new Button{Content="Cancel",Width=75,Height=23,IsCancel=true,Margin=new Thickness(0,0,12,0),VerticalAlignment=V.Center,HorizontalAlignment=H.Right};logCancel.Click+=(s,e)=>logAsk.Visibility=Visibility.Collapsed;bottom.Children.Add(logCancel);DockIt(box,bottom,Dock.Bottom);
   var mid=new StackPanel{Orientation=R.Horizontal,HorizontalAlignment=H.Center,Margin=new Thickness(14,20,14,18)};
   Action<string,string,string,Action> big=(label,file,glyph,act)=>{
    var art=TryArtPng(file+".png");var hover=TryArtPng(file+"-Hover.png");
    FrameworkElement face;if(art!=null){var im=new Im{Source=art,Width=33,Height=33};if(hover!=null){im.MouseEnter+=(s,e)=>im.Source=hover;im.MouseLeave+=(s,e)=>im.Source=art;}face=im;}
    else{var t=T(glyph,17,white,true);t.HorizontalAlignment=H.Center;t.VerticalAlignment=V.Center;face=new Border{Width=33,Height=33,CornerRadius=new CornerRadius(5),Background=G("FFE285","F28B00"),BorderBrush=white,BorderThickness=new Thickness(1.5),Child=t};}
    var col=new StackPanel{Width=110};col.Children.Add(face);var l=T(label,11,white);l.HorizontalAlignment=H.Center;l.Margin=new Thickness(0,6,0,0);col.Children.Add(l);
    var cell=Box(col,clear,4);cell.Cursor=Cursors.Hand;cell.ToolTip=label;mid.Children.Add(Cmd(cell,label,()=>{logAsk.Visibility=Visibility.Collapsed;Log("SESSION "+label);act();}));
   };
   big("Switch User","Logoff-SwitchUser","⇆",()=>LockWorkStation());
   big("Log Off","Logoff-LogOff","↩",()=>Power("/l"));
   box.Children.Add(new Border{Child=mid,Background=G("5A7EDC","3B5FCC","2C4EB9")});
   var frame=new Border{Child=box,HorizontalAlignment=H.Center,VerticalAlignment=V.Center,Effect=Shadow(3,10,.55)};
   logAsk.Children.Add(frame);KeyboardNavigation.SetTabNavigation(logAsk,KeyboardNavigationMode.Cycle);stage.Children.Add(logAsk);
  }
  logAsk.Visibility=Visibility.Visible;logCancel.Focus();
 }
 [DllImport("user32.dll")]static extern bool LockWorkStation();
 Grid offAsk;Button offCancel;
 void TurnOff(){
  HideStart();if(paused)return;if(!testing)Front();
  if(offAsk==null){
   offAsk=new Grid{Background=B("66000000")};
   var box=new DockPanel{Width=312};
   var top=new DockPanel{Height=46,Background=B("00309C")};var tt=T("Turn off computer",15,white,false);tt.FontFamily=new FontFamily(Trebuchet);tt.Margin=new Thickness(12,0,0,0);tt.VerticalAlignment=V.Center;DockIt(top,new Border{Child=Flag(),Width=30,Height=30,Margin=new Thickness(0,0,10,0)},Dock.Right);top.Children.Add(tt);DockIt(box,top,Dock.Top);
   var bottom=new DockPanel{Height=46,Background=B("00309C")};offCancel=new Button{Content="Cancel",Width=75,Height=23,IsCancel=true,Margin=new Thickness(0,0,12,0),VerticalAlignment=V.Center,HorizontalAlignment=H.Right};offCancel.Click+=(s,e)=>offAsk.Visibility=Visibility.Collapsed;bottom.Children.Add(offCancel);DockIt(box,bottom,Dock.Bottom);
   var mid=new UniformGrid{Columns=3,Margin=new Thickness(14,20,14,18)};
   Action<string,string,string,string,Action> big=(label,c1,c2,glyph,act)=>{
    var art=TryArtPng("Power-"+label.Replace(" ","")+".png");var artHover=TryArtPng("Power-"+label.Replace(" ","")+"-Hover.png");
    var face=new Border{Width=33,Height=33,CornerRadius=new CornerRadius(5),Background=G(c1,c2),BorderBrush=white,BorderThickness=new Thickness(1.5),Child=T(glyph,17,white,true)};((TextBlock)face.Child).HorizontalAlignment=H.Center;((TextBlock)face.Child).VerticalAlignment=V.Center;
    if(art!=null){var im=new Im{Source=art,Width=33,Height=33};face.Child=im;face.Background=null;face.BorderThickness=new Thickness(0);if(artHover!=null){face.MouseEnter+=(s,e)=>im.Source=artHover;face.MouseLeave+=(s,e)=>im.Source=art;}}
    var col=new StackPanel();col.Children.Add(face);var l=T(label,11,white);l.HorizontalAlignment=H.Center;l.Margin=new Thickness(0,6,0,0);col.Children.Add(l);
    var cell=Box(col,clear,4);cell.Cursor=Cursors.Hand;cell.ToolTip=label;mid.Children.Add(Cmd(cell,label,()=>{offAsk.Visibility=Visibility.Collapsed;Log("POWER "+label);act();}));
   };
   big("Stand By","FFE680","E0A800","☾",()=>System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend,false,false));
   big("Turn Off","FF8A6E","D8371B","⏻",()=>Power("/s /t 0"));
   big("Restart","8CE07A","2F9E26","↻",()=>Power("/r /t 0"));
   box.Children.Add(new Border{Child=mid,Background=G("5A7EDC","3B5FCC","2C4EB9")});
   var frame=new Border{Child=box,HorizontalAlignment=H.Center,VerticalAlignment=V.Center,Effect=Shadow(3,10,.55)};
   offAsk.Children.Add(frame);KeyboardNavigation.SetTabNavigation(offAsk,KeyboardNavigationMode.Cycle);stage.Children.Add(offAsk);
  }
  offAsk.Visibility=Visibility.Visible;offCancel.Focus();
 }
 // XP-style full-screen screens: the black boot screen with the moving blue loading bar, and the blue "Windows is shutting down" screen.
 static Window splash;static DateTime splashAt;static bool splashUp,signinStart;static string previewSaver;
 static Window XPScreen(bool boot,string msg){
  var root=new Grid{Background=boot?Brushes.Black:(Brush)B("5A7EDC")};
  bool welcome=msg=="welcome";
  var bg=boot?null:TryArtPng(welcome?"Welcome-Background.png":"Shutdown-Background.png");
  if(bg!=null)root.Background=new ImageBrush(bg){Stretch=Stretch.UniformToFill};
  else if(!boot){
   var topBand=new Border{Height=78,VerticalAlignment=V.Top,Background=B("00309C")};var line=new Border{Height=2,VerticalAlignment=V.Top,Margin=new Thickness(0,78,0,0),Background=Horiz("5A7EDC:0","FFFFFF:0.5","5A7EDC:1")};
   var botBand=new Border{Height=78,VerticalAlignment=V.Bottom,Background=B("1D32A0")};var line2=new Border{Height=2,VerticalAlignment=V.Bottom,Margin=new Thickness(0,0,0,78),Background=Horiz("1D32A0:0","F49937:0.5","1D32A0:1")};
   root.Children.Add(topBand);root.Children.Add(line);root.Children.Add(botBand);root.Children.Add(line2);
   root.Background=new RadialGradientBrush((Color)ColorConverter.ConvertFromString("#7B9CEB"),(Color)ColorConverter.ConvertFromString("#5274D9")){RadiusX=.6,RadiusY=.7};
  }
  var mid=new StackPanel{HorizontalAlignment=H.Center,VerticalAlignment=V.Center};
  var logo=new Grid{Width=boot?128:72,Height=boot?128:72,HorizontalAlignment=H.Center};var lsrc=(boot?TryArtPng("Boot-Logo.png"):null)??TryArtPng("Start-Logo.png");if(lsrc!=null)logo.Children.Add(new Im{Source=lsrc,Stretch=Stretch.Uniform});
  var word=new StackPanel{Orientation=R.Horizontal,HorizontalAlignment=H.Center,Margin=new Thickness(0,10,0,0)};
  var w1=T("Windows",boot?38:30,white,true);w1.FontFamily=new FontFamily("Franklin Gothic Medium");var w2=T("xp",boot?22:20,B("FF6A00"),true);w2.FontFamily=new FontFamily("Franklin Gothic Medium");w2.Margin=new Thickness(3,0,0,0);w2.VerticalAlignment=V.Top;
  word.Children.Add(w1);word.Children.Add(w2);
  if(boot){mid.Children.Add(logo);mid.Children.Add(word);}
  else{var row=new StackPanel{Orientation=R.Horizontal,HorizontalAlignment=H.Center};row.Children.Add(logo);word.VerticalAlignment=V.Center;word.Margin=new Thickness(14,0,0,0);row.Children.Add(word);mid.Children.Add(row);}
  if(boot){
   var barArt=TryArtPng("Boot-Bar.png");var track=new Border{Width=160,Height=16,Margin=new Thickness(0,60,0,0),CornerRadius=new CornerRadius(4),BorderBrush=B("B2B2B2"),BorderThickness=new Thickness(1.5),Background=Brushes.Black,HorizontalAlignment=H.Center,ClipToBounds=true};
   var lane=new Canvas{ClipToBounds=true};var chunks=new StackPanel{Orientation=R.Horizontal};
   var chunkArt=TryArtPng("Boot-Chunk.png");for(int i=0;i<3;i++)chunks.Children.Add(chunkArt!=null?(FrameworkElement)new Im{Source=chunkArt,Width=9,Height=10,Margin=new Thickness(1,0,1,0)}:new Border{Width=9,Height=10,Margin=new Thickness(1,0,1,0),CornerRadius=new CornerRadius(1.5),Background=G("6E8EFF:0","2838C7:0.55","4F75F2:1")});
   Canvas.SetTop(chunks,1.5);lane.Children.Add(chunks);track.Child=lane;if(barArt!=null){track.Background=new ImageBrush(barArt);track.BorderThickness=new Thickness(0);lane.Margin=new Thickness(3,3,3,3);Canvas.SetTop(chunks,0);}mid.Children.Add(track);
   chunks.BeginAnimation(Canvas.LeftProperty,new System.Windows.Media.Animation.DoubleAnimation(-31,157,TimeSpan.FromMilliseconds(1150)){RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever});
  }else if(welcome){mid.Children.Clear();mid.Margin=new Thickness(0,0,560,0);var wtArt=TryArtPng("Welcome-Text.png");if(wtArt!=null){mid.Children.Add(new Im{Source=wtArt,Width=420,Height=110});}else{var wt=T("welcome",64,white,true);wt.FontStyle=FontStyles.Italic;wt.FontFamily=new FontFamily("Franklin Gothic Medium");wt.Effect=new DropShadowEffect{ShadowDepth=2,BlurRadius=3,Opacity=.45};mid.Children.Add(wt);}}
  else{var m=T(msg,22,white,false);m.FontFamily=new FontFamily(Trebuchet);m.HorizontalAlignment=H.Center;m.Margin=new Thickness(0,34,0,0);mid.Children.Add(m);}
  root.Children.Add(mid);
  if(boot){var c=T("Windows XP desktop for this laptop",11,B("8A8A8A"));c.HorizontalAlignment=H.Left;c.VerticalAlignment=V.Bottom;c.Margin=new Thickness(24,0,0,20);root.Children.Add(c);}
  // Credit on the startup screens in every build: boot splash (under the loading bar) and welcome screen (bottom left).
  if(boot){var bc=T(Credit,11,B("9A9A9A"));bc.HorizontalAlignment=H.Center;bc.Margin=new Thickness(0,26,0,0);bc.IsHitTestVisible=false;mid.Children.Add(bc);}
  else if(welcome){var wc=T(Credit,11,white);wc.Opacity=.8;wc.Effect=new DropShadowEffect{ShadowDepth=1,BlurRadius=2,Opacity=.6};wc.HorizontalAlignment=H.Left;wc.VerticalAlignment=V.Bottom;wc.Margin=new Thickness(24,0,0,24);wc.IsHitTestVisible=false;root.Children.Add(wc);}
  var w=new Window{Title=boot?"Windows XP starting":"Windows XP power",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,Content=root,Background=Brushes.Black,Left=0,Top=0,Cursor=boot?Cursors.Wait:Cursors.Arrow};
  w.Width=SystemParameters.PrimaryScreenWidth;w.Height=SystemParameters.PrimaryScreenHeight;w.Loaded+=(s,e)=>{var h=new System.Windows.Interop.WindowInteropHelper(w).Handle;SetWindowPos(h,new IntPtr(-1),0,0,0,0,0x13);};
  if(boot||welcome)w.ContentRendered+=(s,e)=>Log(boot?"SPLASH boot rendered":"SPLASH welcome rendered");
  return w;
 }
 static void CloseSplash(){
  if(splash==null)return;var left=TimeSpan.FromSeconds(3.2)-(DateTime.Now-splashAt);var w=splash;splash=null;
  Action done=()=>{if(signinStart){signinStart=false;try{var wl=XPScreen(false,"welcome");w.Close();splashUp=true;wl.Closed+=(s2,e2)=>splashUp=false;wl.Show();var t2=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1.8)};t2.Tick+=(s3,e3)=>{t2.Stop();wl.Close();};t2.Start();return;}catch{}}w.Close();};
  if(left<=TimeSpan.Zero){done();return;}
  var t=new DispatcherTimer{Interval=left};t.Tick+=(s,e)=>{t.Stop();done();};t.Start();
 }
 static void Power(string a){
  var w=XPScreen(false,a.StartsWith("/r")?"Windows is restarting...":a.StartsWith("/l")?"Logging off...":"Windows is shutting down...");try{w.Show();}catch{}
  var t=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2.2)};t.Tick+=(s,e)=>{t.Stop();PowerNow(a);};t.Start();
 }
 static void PowerNow(string a){try{Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),a){UseShellExecute=false,CreateNoWindow=true});}catch(Exception ex){Log("POWER failed "+ex.GetType().Name);}}
 void CancelExit(){if(exitAsk!=null)exitAsk.Visibility=Visibility.Collapsed;}
 void ShowNative(){HideStart();RestoreNativeBar();if(band!=null&&band.IsVisible){band.Hide();Log("HIDE XP bar at user request");}Log("MINIMIZE to Windows");WindowState=WindowState.Minimized;}
 // Start menu: its own topmost window above the XP bar, so opening Start never pulls the desktop window over the user's app.
 Window startWin;IntPtr before,lastOutside;DateTime startClosedAt=DateTime.MinValue;
 void MakeStartWindow(){
  LoadAppList();
  var host=new Grid{Margin=new Thickness(0,8,10,0)};host.Children.Add(start);
  startWin=new Window{Title="Windows XP Start",WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,ShowActivated=true,Topmost=true,
   ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,WindowStartupLocation=WindowStartupLocation.Manual,Content=host,UseLayoutRounding=true,SnapsToDevicePixels=true,
   FontFamily=new FontFamily(Tahoma),FontSize=11,Foreground=Brushes.Black,Cursor=Cursor};
  AlignUI(startWin);
  startWin.SourceInitialized+=(s,e)=>{Guard(startWin);var src=System.Windows.Interop.HwndSource.FromHwnd(Hwnd(startWin));if(src!=null)src.AddHook(BandHook);};
  new System.Windows.Interop.WindowInteropHelper(startWin).EnsureHandle();
  startWin.PreviewKeyDown+=Keys;
  startWin.Closing+=(s,e)=>{if(!closing){e.Cancel=true;CloseStart(true);}};
  // Windows behaviour: start typing with the Start menu open and it searches.
  startWin.PreviewTextInput+=(s,e)=>{if(searchBox==null||searchBox.IsKeyboardFocused||String.IsNullOrEmpty(e.Text)||char.IsControl(e.Text[0]))return;searchBox.Focus();searchBox.Text+=e.Text;searchBox.CaretIndex=searchBox.Text.Length;e.Handled=true;};
  startWin.Deactivated+=(s,e)=>Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{if(programPopup!=null&&programPopup.IsOpen)return;if(!startWin.IsActive)CloseStart(false);}));
 }
 void FocusStart(){KeyboardNavigation.SetTabNavigation(start,KeyboardNavigationMode.Cycle);KeyboardNavigation.SetDirectionalNavigation(start,KeyboardNavigationMode.Cycle);startLeft.Children.OfType<Border>().First().Focus();}
 void OpenStart(){
  if(startWin==null){start.Visibility=Visibility.Visible;startButton.Opacity=.80;FocusStart();return;}
  var scr=LaptopScreen();if(scr==null){SuspendPanel();return;}
  var fg=GetForegroundWindow();before=Own(fg)||!Usable(fg)?Outside():fg;Log("START open, will return to "+Describe(before));
  start.Visibility=Visibility.Visible;startButton.Opacity=.80;
  var h=Hwnd(startWin);Cover(h,true);double k=scr.Dpi/96.0;
  startWin.Left=scr.Bounds.Left/k;startWin.Top=Math.Max(scr.Bounds.Top/k,scr.WorkingArea.Bottom/k-620);
  startWin.Show();startWin.UpdateLayout();
  Side r;if(GetWindowRect(h,out r))SetWindowPos(h,IntPtr.Zero,scr.Bounds.Left,Math.Max(scr.Bounds.Top,scr.WorkingArea.Bottom-(r.bottom-r.top)),0,0,0x15);
  Cover(h,false);startWin.Activate();FocusStart();
 }
 TextBox searchBox;StackPanel searchResults;ScrollViewer searchHost;Grid startHalves;DispatcherTimer searchTimer;int searchGen;Action searchFirst;
 static List<KeyValuePair<string,string>> appList=new List<KeyValuePair<string,string>>();
 static readonly string[][] settingsPages={new[]{"Display","ms-settings:display"},new[]{"Sound","ms-settings:sound"},new[]{"Bluetooth & devices","ms-settings:bluetooth"},new[]{"Wi-Fi","ms-settings:network-wifi"},new[]{"Network & internet","ms-settings:network"},new[]{"Personalization","ms-settings:personalization"},new[]{"Background","ms-settings:personalization-background"},new[]{"Colors","ms-settings:colors"},new[]{"Installed apps","ms-settings:appsfeatures"},new[]{"Default apps","ms-settings:defaultapps"},new[]{"Startup apps","ms-settings:startupapps"},new[]{"Accounts","ms-settings:accounts"},new[]{"Date & time","ms-settings:dateandtime"},new[]{"Language & region","ms-settings:regionlanguage"},new[]{"Windows Update","ms-settings:windowsupdate"},new[]{"Privacy & security","ms-settings:privacy"},new[]{"Power & battery","ms-settings:powersleep"},new[]{"Storage","ms-settings:storagesense"},new[]{"Mouse","ms-settings:mousetouchpad"},new[]{"Touchpad","ms-settings:devices-touchpad"},new[]{"Keyboard","ms-settings:keyboard"},new[]{"Printers & scanners","ms-settings:printers"},new[]{"Notifications","ms-settings:notifications"},new[]{"Night light","ms-settings:nightlight"},new[]{"About this PC","ms-settings:about"},new[]{"Volume mixer","ms-settings:apps-volume"},new[]{"Screen saver","@saver"},new[]{"Control Panel","@control"}};
 static void LoadAppList(){
  var t=new System.Threading.Thread(()=>{try{var st=Type.GetTypeFromProgID("Shell.Application");object sh=Activator.CreateInstance(st);
   object ns=st.InvokeMember("NameSpace",BindingFlags.InvokeMethod,null,sh,new object[]{"shell:AppsFolder"});object items=ns.GetType().InvokeMember("Items",BindingFlags.InvokeMethod,null,ns,null);
   int n=(int)items.GetType().InvokeMember("Count",BindingFlags.GetProperty,null,items,null);var list=new List<KeyValuePair<string,string>>();
   for(int i=0;i<n;i++){object it=items.GetType().InvokeMember("Item",BindingFlags.InvokeMethod,null,items,new object[]{i});string nm=(string)it.GetType().InvokeMember("Name",BindingFlags.GetProperty,null,it,null);string pth=(string)it.GetType().InvokeMember("Path",BindingFlags.GetProperty,null,it,null);if(!String.IsNullOrEmpty(nm)&&!String.IsNullOrEmpty(pth))list.Add(new KeyValuePair<string,string>(nm,pth));}
   appList=list;Log("SEARCH indexed "+list.Count+" apps");}catch(Exception ex){Log("SEARCH app list failed: "+ex.Message);}});
  t.SetApartmentState(System.Threading.ApartmentState.STA);t.IsBackground=true;t.Start();
 }
 FrameworkElement MakeSearchRow(){
  searchBox=new TextBox{FontFamily=new FontFamily(Tahoma),FontSize=12,BorderThickness=new Thickness(0),Background=Brushes.Transparent,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(2,0,2,0)};
  var hint=T("Search apps, settings, files and the web",11,B("8A8A8A"));hint.IsHitTestVisible=false;hint.Margin=new Thickness(5,0,0,0);hint.VerticalAlignment=V.Center;
  var glass=ArtIcon(10,16);glass.Margin=new Thickness(6,0,4,0);
  var g=new Grid();g.Children.Add(searchBox);g.Children.Add(hint);
  var row=new DockPanel{Height=28};DockIt(row,glass,Dock.Left);row.Children.Add(g);
  var frame=new Border{Child=row,Background=white,BorderBrush=B("7F9DB9"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3),Margin=new Thickness(8,5,8,5)};
  searchTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(140)};searchTimer.Tick+=(s,e)=>{searchTimer.Stop();RunSearch(searchBox.Text.Trim());};
  searchBox.TextChanged+=(s,e)=>{hint.Visibility=searchBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;searchTimer.Stop();searchTimer.Start();};
  searchBox.PreviewKeyDown+=(s,e)=>{
   if(e.Key==Key.Enter){e.Handled=true;searchTimer.Stop();RunSearch(searchBox.Text.Trim());if(searchFirst!=null)searchFirst();}
   else if(e.Key==Key.Escape&&searchBox.Text.Length>0){e.Handled=true;searchBox.Text="";}
   else if(e.Key==Key.Down&&searchResults.Children.Count>0){e.Handled=true;foreach(UIElement c in searchResults.Children)if(c.Focusable){c.Focus();break;}}};
  return new Border{Child=frame,Background=B("D3E5FA"),BorderBrush=B("95BDEE"),BorderThickness=new Thickness(0,1,0,0)};
 }
 void SearchHeader(string text){var t=T(text,11,B("0A246A"),true);t.Margin=new Thickness(6,6,0,2);searchResults.Children.Add(t);searchResults.Children.Add(Rule());}
 void RunSearch(string q){
  int gen=++searchGen;searchFirst=null;searchResults.Children.Clear();
  if(q.Length==0){searchHost.Visibility=Visibility.Collapsed;startHalves.Visibility=Visibility.Visible;return;}
  searchHost.Visibility=Visibility.Visible;startHalves.Visibility=Visibility.Hidden;
  string ql=q.ToLowerInvariant();
  Func<string,int> rank=nm=>{string l=nm.ToLowerInvariant();if(l==ql)return 0;if(l.StartsWith(ql))return 1;if(l.Split(' ','-','_','.').Any(w=>w.StartsWith(ql)))return 2;if(l.Contains(ql))return 3;return 9;};
  var apps=appList.Where(a=>rank(a.Key)<9&&!a.Value.StartsWith("http")).OrderBy(a=>rank(a.Key)).ThenBy(a=>a.Key.Length).Take(6).ToList();
  var extra=new List<KeyValuePair<string,Action>>();
  if("pinball".Contains(ql)||ql.Contains("pinball"))extra.Add(new KeyValuePair<string,Action>("Pinball",()=>PinballGame.Open(this,root)));
  if(apps.Count>0||extra.Count>0){SearchHeader("Apps");
   foreach(var x in extra){var a=x.Value;Action go=()=>{CloseStart(false);a();};if(searchFirst==null)searchFirst=go;searchResults.Children.Add(IconLink(x.Key,PinballIcon(),12,go,24,"Game"));}
   foreach(var a in apps){string path=a.Value;string parse=path.Contains(":\\")||path.StartsWith("\\\\")?path:@"shell:AppsFolder\"+path;Action go=()=>{CloseStart(false);if(path.Contains(":\\"))OpenExternal(path);else Place(@"shell:AppsFolder\"+path);};if(searchFirst==null)searchFirst=go;searchResults.Children.Add(IconLink(a.Key,AppIcon(parse,24),12,go,24,"App"));}}
  var sets=settingsPages.Where(x=>rank(x[0])<9).OrderBy(x=>rank(x[0])).Take(4).ToList();
  if(sets.Count>0){SearchHeader("Settings");foreach(var x in sets){string uri=x[1];Action go=()=>{CloseStart(false);if(uri.StartsWith("@"))Nav(uri);else Q(uri);};if(searchFirst==null)searchFirst=go;searchResults.Children.Add(Link(x[0],8,go,false,24,null,"System settings"));}}
  var filesHead=new StackPanel();searchResults.Children.Add(filesHead);
  Action web=()=>{CloseStart(false);Q("https://www.bing.com/search?q="+Uri.EscapeDataString(q));};
  SearchHeader("Search the web");searchResults.Children.Add(Link(q+" - See web results",4,web,false,24));if(searchFirst==null)searchFirst=web;
  // files and folders from the Windows Search index, off the UI thread
  Task.Factory.StartNew(()=>{var found=new List<string[]>();
   try{using(var c=new System.Data.OleDb.OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';")){c.Open();
     string like=q.Replace("'","''").Replace("[","[[]").Replace("%","[%]").Replace("_","[_]");
     var cmd=new System.Data.OleDb.OleDbCommand("SELECT TOP 8 System.ItemPathDisplay, System.ItemNameDisplay, System.ItemFolderPathDisplay FROM SystemIndex WHERE SCOPE='file:' AND System.ItemNameDisplay LIKE '%"+like+"%' ORDER BY System.Search.Rank DESC, System.DateModified DESC",c);
     using(var r=cmd.ExecuteReader())while(r.Read()){string pth=r.IsDBNull(0)?null:r.GetString(0);if(pth!=null)found.Add(new[]{pth,r.IsDBNull(1)?Path.GetFileName(pth):r.GetString(1),r.IsDBNull(2)?"":r.GetString(2)});}}}
   catch(Exception ex){Log("SEARCH files failed: "+ex.Message);}
   return found;}).ContinueWith(tk=>{
    if(gen!=searchGen||tk.Result.Count==0)return;
    var t=T("Documents and folders",11,B("0A246A"),true);t.Margin=new Thickness(6,6,0,2);filesHead.Children.Add(t);filesHead.Children.Add(Rule());
    foreach(var f in tk.Result){string pth=f[0];Action go=()=>{CloseStart(false);if(Directory.Exists(pth))Dir(pth);else OpenExternal(pth);};filesHead.Children.Add(IconLink(f[1],AppIcon(pth,24),13,go,24,f[2]));}
   },TaskScheduler.FromCurrentSynchronizationContext());
 }
 void CloseStart(bool restore){
  if(start==null||start.Visibility!=Visibility.Visible)return;
  if(searchBox!=null&&searchBox.Text.Length>0)searchBox.Text="";
  start.Visibility=Visibility.Collapsed;startButton.Opacity=1;startClosedAt=DateTime.Now;
  if(programPopup!=null)programPopup.IsOpen=false;
  if(startWin==null){if(restore&&(IsActive||(band!=null&&band.IsActive))&&startKey!=null){if(band!=null&&band.IsVisible)band.Activate();startKey.Focus();}return;}
  bool ours=Own(GetForegroundWindow());startWin.Hide();
  var target=before;before=IntPtr.Zero;
  if(restore&&ours){
   if(Usable(target)&&SetForegroundWindow(target)){Log("START closed, focus back to "+Describe(target));return;}
   Log("START closed, could not return focus to "+Describe(target));
   if(band!=null&&band.IsVisible){band.Activate();startKey.Focus();}else Front();
  }
 }
 bool Own(IntPtr w){return w!=IntPtr.Zero&&(w==Hwnd(band)||w==Hwnd(startWin)||w==Hwnd(this));}
 // The app to hand focus back to: the one in front just before the XP bar was clicked, else the last one the watcher saw.
 DateTime lastOutsideAt=DateTime.MinValue;
 IntPtr Outside(){if((DateTime.Now-lastOutsideAt).TotalSeconds<3&&Usable(lastOutside))return lastOutside;return Usable(recentFront)?recentFront:Hwnd(this);}
 static string Describe(IntPtr w){if(w==IntPtr.Zero)return "nothing";var t=new StringBuilder(80);GetWindowText(w,t,80);return "'"+t+"'";}
 bool Usable(IntPtr w){return w!=IntPtr.Zero&&IsWindow(w)&&NativeBars.IsWindowVisible(w)&&!IsIconic(w)&&NativeBars.MonitorFromWindow(w,2)==NativeBars.MonitorFromWindow(Hwnd(this),2);}
 void HideStart(){CloseStart(false);}
 void ToggleStart(){
  if(paused||closing)return;
  if(start.Visibility==Visibility.Visible){CloseStart(true);return;}
  // A click on the Start button first deactivates the open menu; don't reopen it on the same click.
  if((DateTime.Now-startClosedAt).TotalMilliseconds<400)return;
  OpenStart();
 }
 static string SpadesPath{get{return Here(@"Games\Spades\Spades.exe");}}
 static ImageSource SpadesIcon(int dip){
  try{
   var file=@"Games\Spades\Art\Spades-"+Physical(dip)+".png";
   if(File.Exists(Here(file)))return LoadPng(file);
  }catch(IOException){}
  return AppIcon(SpadesPath,dip)??GetArt(12,dip);
 }
 void LaunchSpades(){
  HideStart();if(!File.Exists(SpadesPath)||paused||LaptopScreen()==null)return;
  try{Process.Start(new ProcessStartInfo(SpadesPath){WorkingDirectory=Path.GetDirectoryName(SpadesPath),UseShellExecute=false});}
  catch(Exception ex){Log("SPADES launch failed "+ex.GetType().Name);}
 }
 void AllPrograms(){
  var pop=programPopup=new ContextMenu{PlacementTarget=startLeft,Placement=PlacementMode.Right,MaxHeight=Math.Max(350,desk.ActualHeight-28),MinWidth=210,Background=white};
  pop.Items.Add(MI("All installed apps",()=>Place("shell:AppsFolder"),0));pop.Items.Add(new Separator());
  // XP's Games folder, pointing at Microsoft's current versions of the classic games that are installed.
  var games=MI("Games",null,12);
  Action<string,string> game=(label,app)=>{var mi=MI(label,()=>Place("shell:AppsFolder\\"+app),14);var ic=AppIcon("shell:AppsFolder\\"+app,16);if(ic!=null)mi.Icon=IconIm(ic,17);games.Items.Add(mi);};
  game("FreeCell","Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe!App");
  game("Minesweeper (Treasure Hunt)","Microsoft.MicrosoftTreasureHunt_8wekyb3d8bbwe!App");
  {var sm=MI("Solitaire",()=>{HideStart();SolitaireGame.Open(this);},14);sm.Icon=IconIm(SolitaireIcon(),17);games.Items.Add(sm);}
  if(File.Exists(SpadesPath)){var sp=MI("Spades",LaunchSpades);sp.Icon=IconIm(SpadesIcon(16),16);games.Items.Add(sp);}
  game("Solitaire Collection","Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe!App");
  game("Spider Solitaire","Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe!App");
  {var pm=MI("Pinball",()=>{HideStart();PinballGame.Open(this,root);},14);pm.Icon=IconIm(PinballIcon(),17);games.Items.Add(pm);}
  games.Items.Add(new Separator());
  game("Mahjong","Microsoft.MicrosoftMahjong_8wekyb3d8bbwe!App");
  game("Sudoku","Microsoft.MicrosoftSudoku_8wekyb3d8bbwe!App");
  game("Jigsaw","Microsoft.MicrosoftJigsaw_8wekyb3d8bbwe!App");
  game("Word Games","Microsoft.Studios.Wordament_8wekyb3d8bbwe!App");
  game("Bingo","Microsoft.MicrosoftBingo_8wekyb3d8bbwe!frima.MicrosoftBingo");
  // XP's Accessories and System Tools folders, opening the Windows 11 programs that are installed, with their real icons.
  Func<string,string,int,MenuItem> appItem=(label,id,fb)=>{var mi=MI(label,()=>Place("shell:AppsFolder\\"+id),fb);var ic=AppIcon("shell:AppsFolder\\"+id,16);if(ic!=null)mi.Icon=IconIm(ic,17);return mi;};
  var acc=MI("Accessories",null,12);
  var sys=MI("System Tools",null,12);
  sys.Items.Add(appItem("Character Map",@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\charmap.exe",13));
  sys.Items.Add(appItem("Registry Editor",@"{F38BF404-1D43-42F2-9305-67DE0B28FC23}\regedit.exe",8));
  sys.Items.Add(appItem("Task Manager","Microsoft.AutoGenerated.{923DD477-5846-686B-A659-0FCCD73851A8}",8));
  sys.Items.Add(new Separator());
  sys.Items.Add(MI("Control Panel",()=>Nav("@control"),8));sys.Items.Add(MI("Display Properties",()=>Q("ms-settings:display"),8));sys.Items.Add(MI("Taskbar and Start Menu",()=>Q("ms-settings:taskbar"),8));
  acc.Items.Add(sys);acc.Items.Add(new Separator());
  acc.Items.Add(appItem("Calculator","Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",8));
  acc.Items.Add(appItem("Command Prompt",@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\cmd.exe",13));
  acc.Items.Add(appItem("Notepad","Microsoft.WindowsNotepad_8wekyb3d8bbwe!App",13));
  acc.Items.Add(appItem("Paint","Microsoft.Paint_8wekyb3d8bbwe!App",14));
  acc.Items.Add(appItem("Snipping Tool","Microsoft.ScreenSketch_8wekyb3d8bbwe!App",14));
  acc.Items.Add(MI("Run...",NativeRun,0));
  acc.Items.Add(MI("Windows Explorer",()=>Nav(Home),0));
  pop.Items.Add(acc);
  pop.Items.Add(games);
  pop.Items.Add(appItem("Internet (Microsoft Edge)","MSEdge",4));pop.Items.Add(appItem("Firefox","308046B0AF4A39CB",4));pop.Items.Add(appItem("Claude","Claude_pzs8sxrjxfjjc!Claude",13));
  pop.Items.Add(new Separator());
  AddPrograms(pop,new[]{Special(F.Programs),Special(F.CommonPrograms)},0);
  bool escape=false;pop.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){escape=true;e.Handled=true;pop.IsOpen=false;}};
  pop.Closed+=(s,e)=>{programPopup=null;if(escape){Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{start.Visibility=Visibility.Visible;startButton.Opacity=.8;programsKey.Focus();}));}else HideStart();};pop.IsOpen=true;
 }
 static string[] Entries(string path){try{return Directory.GetFileSystemEntries(path);}catch{return new string[0];}}
 void AddPrograms(ItemsControl parent,string[] dirs,int depth){
  var list=dirs.SelectMany(d=>Entries(d)).Where(x=>Directory.Exists(x)||Path.GetExtension(x).Equals(".lnk",StringComparison.OrdinalIgnoreCase)).Where(x=>!String.Equals(Path.GetFileName(x),"Startup",StringComparison.OrdinalIgnoreCase)).GroupBy(x=>Path.GetFileNameWithoutExtension(x),StringComparer.OrdinalIgnoreCase).OrderByDescending(g=>Directory.Exists(g.First())).ThenBy(g=>g.Key);
  foreach(var group in list){
   var paths=group.ToArray();string p=paths[0];bool dir=Directory.Exists(p);
   var menu=MI(group.Key.Replace("_","__"),null,dir?12:0);
   if(dir&&depth<6){menu.Items.Add(MI("Loading…"));menu.SubmenuOpened+=(s,e)=>{if(e.OriginalSource==menu){menu.Items.Clear();AddPrograms(menu,paths,depth+1);if(menu.Items.Count==0)menu.Items.Add(MI("Open folder",()=>Dir(p)));}};}
   else menu.Click+=(s,e)=>{e.Handled=true;if(dir)Dir(p);else OpenExternal(p);};
   parent.Items.Add(menu);
  }
 }
 static string MenuImageName(string title){
  switch(title){
   case "E-mail":return "Email";
   case "File Explorer":return "Explorer";
   case "My Network Places":return "Network";
   case "Printers and Faxes":return "Printers";
   case "Help and Support":return "Help";
   case "Run...":return "Run";
   default:return title.Replace(" ","");
  }
 }
 static Border MenuLink(string title,int n,Action action,bool bold,int size,Brush color=null,string note=null){
  var item=Link(title,n,action,bold,size,color,note);
  var pic=SizedArt("StartMenu-"+MenuImageName(title),size,false);
  var icon=((DockPanel)item.Child).Children.OfType<Im>().FirstOrDefault();
  if(pic!=null&&icon!=null)icon.Source=pic;
  return item;
 }
 void StartMenu(){
  DockPanel shell=new DockPanel();
  var header=Line();var badge=Box(new Im{Width=42,Height=42,Stretch=Stretch.UniformToFill,Source=(((DockPanel)Content).Background is ImageBrush)?((ImageBrush)((DockPanel)Content).Background).ImageSource:null},G("FDFEFF","A8D6FF"),1);badge.CornerRadius=new CornerRadius(4);badge.BorderBrush=white;badge.BorderThickness=new Thickness(2);badge.Margin=new Thickness(5,4,8,4);var upic=TryArtPng("User-Picture.png");var uframe=TryArtPng("User-Frame.png");if(upic!=null&&uframe!=null){var ug=new Grid{Width=54,Height=54,Margin=new Thickness(5,4,8,4)};ug.Children.Add(new Im{Source=upic,Width=48,Height=48});ug.Children.Add(new Im{Source=uframe,Width=54,Height=54});header.Children.Add(ug);}else header.Children.Add(badge);
  var user=T("nyx",17,white,true);user.Effect=Shadow(1,2,.85);user.MaxWidth=300;header.Children.Add(user);
  var hdrBox=Box(header,ArtBrush("Start-Header.png",G("1868CE:0","0E60CB:0.12","0E60CB:0.20","1164CF:0.32","1667CF:0.33","1B6CD3:0.47","1E70D9:0.54","2476DC:0.60","297AE0:0.65","3482E3:0.77","3786E5:0.79","428EE9:0.90","4791EB:1")));hdrBox.MinHeight=64;DockIt(shell,hdrBox,Dock.Top);
  var amber=Box(null,B("F49937"));amber.Height=2;amber.Background=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0),GradientStops=new GradientStopCollection{new GradientStop(Colors.White,0),new GradientStop(Colors.DarkOrange,.45),new GradientStop(Colors.Orange,.7),new GradientStop(Colors.White,1)}};DockIt(shell,amber,Dock.Top);
  var bottom=Line();bottom.HorizontalAlignment=H.Right;
  Action<string,string,string,Action> foot=(glyph,label,color,act)=>{
   var r=Line();
   var artIcon=TryArtPng(color=="red"?"Power.png":"Logoff.png");
   if(artIcon!=null){
    var im=new Im{Source=artIcon,Width=28,Height=28,Stretch=Stretch.Uniform};
    RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);
    r.Children.Add(im);
    var artHov=TryArtPng(color=="red"?"Power-Hover.png":"Logoff-Hover.png");if(artHov!=null){var a0=artIcon;r.MouseEnter+=(s2,e2)=>im.Source=artHov;r.MouseLeave+=(s2,e2)=>im.Source=a0;}
   }else{
    var b=Glyph(glyph,label,act,color=="red");var symbol=(Border)b.Content;b.Content=null;symbol.Background=G(color=="red"?"FFAD84":"FFE285",color=="red"?"D8340D":"F28B00");r.Children.Add(symbol);
   }
   var t=T(label,11,white);t.Margin=new Thickness(4,0,8,0);r.Children.Add(t);var q=Box(r,clear,3);q.MouseEnter+=(s,e)=>q.Background=B("3C7FE6");q.MouseLeave+=(s,e)=>q.Background=clear;bottom.Children.Add(Cmd(q,label,act));
  };
  foot("↩","Log Off","gold",LogOff);foot("⏻","Turn Off Computer","red",TurnOff);
  var footBox=Box(bottom,ArtBrush("Start-Footer.png",G("4282D6:0","3B85E0:0.03","418AE3:0.05","418AE3:0.17","3C87E2:0.21","3786E4:0.26","3482E3:0.29","2E7EE1:0.39","2374DF:0.49","2072DB:0.57","196EDB:0.62","176BD8:0.72","1468D5:0.75","1165D2:0.83","0F61CB:0.88","0F61CB:1")),4);footBox.MinHeight=40;DockIt(shell,footBox,Dock.Bottom);
  DockIt(shell,MakeSearchRow(),Dock.Bottom);
  var halves=new Grid();halves.ColumnDefinitions.Add(new ColumnDefinition());halves.ColumnDefinitions.Add(new ColumnDefinition());
  var left=startLeft=new StackPanel{Margin=new Thickness(3,4,3,0)};KeyboardNavigation.SetDirectionalNavigation(left,KeyboardNavigationMode.Continue);
  left.Children.Add(MenuLink("Internet",4,()=>Browser(),true,32,null,"Default web browser"));
  left.Children.Add(MenuLink("E-mail",5,()=>Q("mailto:"),true,32,null,"Default mail app"));left.Children.Add(Rule());
  
  left.Children.Add(IconLink("Claude",SizedArt("StartMenu-Claude",32,false)??AppIcon(@"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude",32),13,()=>Place(@"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude"),32));
  left.Children.Add(IconLink("Firefox",AppIcon(@"shell:AppsFolder\308046B0AF4A39CB",32),4,()=>Place(@"shell:AppsFolder\308046B0AF4A39CB"),32));
  left.Children.Add(MenuLink("Notepad",13,()=>Win("notepad.exe"),false,32));
  left.Children.Add(MenuLink("Paint",14,()=>Place(@"shell:AppsFolder\Microsoft.Paint_8wekyb3d8bbwe!App"),false,32));
  left.Children.Add(MenuLink("Calculator",8,()=>Win("calc.exe"),false,32));
  left.Children.Add(MenuLink("File Explorer",12,()=>Place("shell:MyComputerFolder"),false,32));
  left.Children.Add(Link("Makeover Plan",13,()=>Nav("@plan"),false,32));
  left.Children.Add(Link("Show Windows desktop",0,()=>ShowNative(),false,28));
  var l=new DockPanel();var lower=new StackPanel();lower.Children.Add(Rule());var prog=programsKey=Link("          All Programs",-1,AllPrograms,true,22);var progRow=new Grid();progRow.Children.Add(prog);var pointer=T("▶",16,B("43A52F"),true);pointer.HorizontalAlignment=H.Right;pointer.Margin=new Thickness(0,0,22,0);pointer.IsHitTestVisible=false;var arrowArt=TryArtPng("AllPrograms-Arrow.png");
  // XP's All Programs pointer is a large plain green arrow (no button box): drawn here as a glossy vector triangle.
  {var tri=Geometry.Parse("M1,1 L17,11 L1,21 Z");
   Func<string,string,Brush> fill=(a,b)=>{var gb=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};gb.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#"+a),0));gb.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#"+b),1));gb.Freeze();return gb;};
   var nf=fill("8EE878","2A9A1C");var hf=fill("B4F5A2","3DB52A");
   var ap=new System.Windows.Shapes.Path{Data=tri,Fill=nf,Stroke=B("1E7A14"),StrokeThickness=1,StrokeLineJoin=PenLineJoin.Round,Width=19,Height=23,HorizontalAlignment=H.Right,VerticalAlignment=V.Center,Margin=new Thickness(0,0,20,0),IsHitTestVisible=false,Effect=Shadow(1,1,.35)};
   progRow.Children.Add(ap);prog.MouseEnter+=(s1,e1)=>ap.Fill=hf;prog.MouseLeave+=(s1,e1)=>ap.Fill=nf;arrowArt=null;pointer=null;}
  if(arrowArt!=null){var arrowHover=TryArtPng("AllPrograms-Arrow-Hover.png")??arrowArt;var ai=new Im{Source=arrowArt,Width=16,Height=16,HorizontalAlignment=H.Right,VerticalAlignment=V.Center,Margin=new Thickness(0,0,22,0),IsHitTestVisible=false};progRow.Children.Add(ai);prog.MouseEnter+=(s1,e1)=>ai.Source=arrowHover;prog.MouseLeave+=(s1,e1)=>ai.Source=arrowArt;}else if(pointer!=null)progRow.Children.Add(pointer);lower.Children.Add(progRow);lower.Margin=new Thickness(4,3,4,5);DockIt(l,lower,Dock.Bottom);l.Children.Add(left);halves.Children.Add(l);
  var right=new StackPanel{Margin=new Thickness(4,5,3,5)};KeyboardNavigation.SetDirectionalNavigation(right,KeyboardNavigationMode.Continue);
  Action<string,int,Action,bool> put=(name,num,go,bold)=>right.Children.Add(MenuLink(name,num,go,bold,24,ink));
  put("My Documents",1,()=>Dir(docs),true);put("My Recent Documents",13,()=>Place("shell:Recent"),false);
  put("My Pictures",6,()=>Dir(pictures),true);put("My Music",7,()=>Dir(music),true);put("My Computer",0,()=>Nav(Home),true);
  put("My Network Places",2,()=>Place("shell:NetworkPlacesFolder"),true);right.Children.Add(Rule());
  put("Control Panel",8,()=>Nav("@control"),false);put("Set Program Access and Defaults",1,()=>Q("ms-settings:defaultapps"),false);put("Printers and Faxes",9,()=>Q("ms-settings:printers"),false);right.Children.Add(Rule());
  put("Help and Support",11,()=>Nav("@help"),false);put("Search",10,()=>Place("shell:SearchHomeFolder"),false);put("Run...",0,NativeRun,false);
  var rt=Box(right,B("D3E5FA"));rt.BorderBrush=B("95BDEE");rt.BorderThickness=new Thickness(1,0,0,0);Grid.SetColumn(rt,1);halves.Children.Add(rt);
  startHalves=halves;var body=new Grid();body.Children.Add(halves);searchHost=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=white,Visibility=Visibility.Collapsed,Content=searchResults=new StackPanel{Margin=new Thickness(4,4,4,4)}};body.Children.Add(searchHost);
  shell.Children.Add(body);
  start=Box(shell,white);start.Width=382;start.BorderThickness=new Thickness(2);start.BorderBrush=B("1854C2");start.CornerRadius=new CornerRadius(6,6,0,0);start.HorizontalAlignment=H.Left;start.VerticalAlignment=V.Bottom;start.Effect=Shadow(3,6,.5);start.Visibility=Visibility.Collapsed;
  start.CornerRadius=new CornerRadius(8,8,0,0);RoundTop(hdrBox,6);AlignUI(shell);AlignUI(start);
  if(testing)stage.Children.Add(start);else MakeStartWindow();
 }
 void NativeRun(){
  HideStart();try{var type=Type.GetTypeFromProgID("Shell.Application");var shell=Activator.CreateInstance(type);type.InvokeMember("FileRun",BindingFlags.InvokeMethod,null,shell,null);Marshal.ReleaseComObject(shell);}catch{Nav("@help");}
 }

 // Round 14 replaces only desktop art. Toolbar and menu resources stay independent.
 readonly Dictionary<string,Im> desktopArt=new Dictionary<string,Im>();
 readonly List<Im> shortcutArrows=new List<Im>();
 bool binFull,queryPending;
 int desktopDpi;
 DateTime binDue;
 [StructLayout(LayoutKind.Sequential)]
 struct BinInfo{public int cbSize;public long bytes,items;}
 [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
 static extern int SHQueryRecycleBinW(string drive,ref BinInfo info);
 static bool? ReadBin(){
  var info=new BinInfo();info.cbSize=Marshal.SizeOf(info);
  try{if(SHQueryRecycleBinW(null,ref info)==0)return info.items>0;}catch(ExternalException){}
  return null;
 }
 static BitmapSource DesktopPng(string item,int dpi,bool full){
  bool arrow=item=="Shortcut-Arrow";
  if(item=="Recycle")item+=full?"Full":"Empty";
  int target=(int)Math.Round((arrow?12:32)*dpi/96.0);
  string stem="Desktop-"+item;List<int> widths;
  if(!variants.TryGetValue(stem,out widths))return null;
  int best=widths.OrderBy(px=>Math.Abs(px-target)).ThenByDescending(px=>px).First();
  return TryArtPng(stem+"-"+best+".png");
 }
 void PaintDesktop(int dpi,bool full){
  if(desktopDpi==dpi&&binFull==full)return;
  desktopDpi=dpi;binFull=full;
  foreach(var pair in desktopArt){
   var image=DesktopPng(pair.Key,dpi,full);if(image!=null)pair.Value.Source=image;
  }
  var badge=DesktopPng("Shortcut-Arrow",dpi,false);
  foreach(var arrow in shortcutArrows)arrow.Source=badge;
 }
 async void RefreshBin(){
  if(testing||closing||paused||queryPending||WindowState==WindowState.Minimized||DateTime.UtcNow<binDue)return;
  queryPending=true;
  try{
   bool? full=await Task.Run((Func<bool?>)ReadBin);
   if(!closing&&full.HasValue)PaintDesktop(desktopDpi,full.Value);
  }catch(Exception ex){Log("DESKTOP bin check "+ex.GetType().Name);}
  finally{binDue=DateTime.UtcNow.AddSeconds(8);queryPending=false;}
 }
 // Small tray glyphs are vector drawn when no matching replacement PNG exists.
 static ImageSource TrayGlyph(bool help,bool hot){
  var bitmap=hot?TryArtPng("Tray-Chevron-20-Hover.png"):SizedArt(help?"Tray-Help":"Tray-Chevron",16,false);
  if(bitmap!=null)return bitmap;
  var scene=new DrawingGroup();
  using(var dc=scene.Open()){
   var blue=new RadialGradientBrush{GradientOrigin=new Point(.36,.18),Center=new Point(.5,.4),RadiusX=.65,RadiusY=.65};
   blue.GradientStops.Add(new GradientStop(((SolidColorBrush)B(hot?"C8F2FF":"88CCFF")).Color,0));
   blue.GradientStops.Add(new GradientStop(((SolidColorBrush)B(help?"2658E2":"237FE0")).Color,.56));
   blue.GradientStops.Add(new GradientStop(((SolidColorBrush)B("0A4BBA")).Color,1));
   dc.DrawEllipse(blue,new Pen(B("C4E8FF"),.85),new Point(8,8),7.45,7.45);
   var stroke=new Pen(Brushes.White,help?1.85:1.55){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
   dc.DrawGeometry(null,stroke,Geometry.Parse(help?"M5.6,5.9 C5.8,2.9 10.7,2.9 10.5,5.7 C10.4,7.6 8,7.3 8,9.5":"M9.5,4.5 L6,8 L9.5,11.5"));
   if(help)dc.DrawEllipse(Brushes.White,null,new Point(8,12.1),1,1);
  }
  var icon=new DrawingImage(scene);icon.Freeze();return icon;
 }
 void DesktopLink(string caption,int n,int row,Action action,string desktopName=null,bool shortcut=false){
  var p=new StackPanel{HorizontalAlignment=H.Center};var dico=ArtIcon(n,32);
  if(caption=="Pinball")dico.Source=PinballIcon();else if(caption=="Solitaire")dico.Source=SolitaireIcon();else if(caption=="Claude"){var ci=AppIcon(@"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude",32);if(ci!=null)dico.Source=ci;}
  if(caption=="Spades")dico.Source=SpadesIcon(32);
  if(desktopName!=null)desktopArt.Add(desktopName,dico);
  var square=new Grid{Width=32,Height=32,Margin=new Thickness(0,3,0,0),SnapsToDevicePixels=true};
  square.Children.Add(dico);
  if(shortcut){
   var arrow=new Im{Width=12,Height=12,HorizontalAlignment=H.Left,VerticalAlignment=V.Bottom,IsHitTestVisible=false};
   RenderOptions.SetBitmapScalingMode(arrow,BitmapScalingMode.HighQuality);shortcutArrows.Add(arrow);square.Children.Add(arrow);
  }
  p.Children.Add(square);
  var t=T(caption,11,white);t.Effect=new DropShadowEffect{BlurRadius=1.5,ShadowDepth=1.4,Direction=315,Color=Colors.Black,Opacity=.9};t.Margin=new Thickness(0,2,0,0);t.TextAlignment=TextAlignment.Center;t.TextWrapping=TextWrapping.Wrap;t.Width=78;p.Children.Add(t);
  var b=Box(p,clear,2);b.Width=84;b.ToolTip=caption;
  var key=Cmd(b,caption,action,true);
  b.MouseEnter+=(s,e)=>b.Background=B("55316AC5");b.MouseLeave+=(s,e)=>b.Background=clear;
  var cm=new ContextMenu();cm.Items.Add(MI("_Open",action,n));key.ContextMenu=cm;desk.Children.Add(key);Canvas.SetLeft(key,5);Canvas.SetTop(key,11+row*80);
 }
  static Cursor ArrowCursor(){
  string[] rows={
   "X","XX","XOX","XOOX","XOOOX","XOOOOX","XOOOOOX","XOOOOOOX","XOOOOOOOX","XOOOOOOOOX",
   "XOOOOOOOOOX","XOOOOOOOOOOX","XOOOOOOXXXXXX","XOOOXOOX","XOOX.XOOX","XOX..XOOX","XX....XOOX","X.....XOOX",".......XX"};
  var mem=new MemoryStream();var w=new BinaryWriter(mem);
  w.Write((ushort)0);w.Write((ushort)2);w.Write((ushort)1);w.Write((byte)32);w.Write((byte)32);w.Write((ushort)0);w.Write((ushort)0);w.Write((ushort)0);w.Write(40+4096+128);w.Write(22);
  w.Write(40);w.Write(32);w.Write(64);w.Write((ushort)1);w.Write((ushort)32);w.Write(0);w.Write(4096);w.Write(0);w.Write(0);w.Write(0);w.Write(0);
  for(int y=31;y>=0;y--)for(int x=0;x<32;x++){
   char p=y<rows.Length&&x<rows[y].Length?rows[y][x]:'.';w.Write(p=='X'?0xff000000U:p=='O'?0xffffffffU:0U);
  }
  for(int y=31;y>=0;y--)for(int i=0;i<4;i++){
   byte mask=0;for(int j=0;j<8;j++){int x=i*8+j;if(y>=rows.Length||x>=rows[y].Length||rows[y][x]=='.')mask|=(byte)(128>>j);}w.Write(mask);
  }
  w.Flush();mem.Position=0;return new Cursor(mem,true);
 }
 Window band;DockPanel barPanel;string tasksSig="",panelSig="";bool hadFocus;
 readonly DispatcherTimer watch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(900)};
 IntPtr recentFront;bool confirmed,positioning;
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int bytes);
 [StructLayout(LayoutKind.Sequential)]struct WindowPosition{public IntPtr handle,after;public int x,y,cx,cy;public uint flags;}
 static void Cover(IntPtr h,bool value){if(h!=IntPtr.Zero){int enabled=value?1:0;DwmSetWindowAttribute(h,13,ref enabled,4);}}
 IntPtr Hwnd(Window w){return w==null?IntPtr.Zero:new System.Windows.Interop.WindowInteropHelper(w).Handle;}
 IntPtr MonitorGuard(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
  if(msg!=0x46||lp==IntPtr.Zero||closing||testing||positioning)return IntPtr.Zero;
  var p=(WindowPosition)Marshal.PtrToStructure(lp,typeof(WindowPosition));
  if((p.flags&0x80)!=0||p.x<=-30000||((p.flags&3)==3&&(p.flags&0x40)==0))return IntPtr.Zero;
  var screen=LaptopScreen();
  if(screen==null||paused){
   Cover(h,true);p.flags|=3;p.flags&=~0x40u;
   Marshal.StructureToPtr(p,lp,false);
   if(!paused)Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(SuspendPanel));
  }else if((p.flags&2)==0){
   var a=screen.WorkingArea;var b=screen.Bounds;
   if(h==Hwnd(this)){p.x=a.Left;p.y=a.Top;}
   else if(h==Hwnd(band)){p.x=b.Left;p.y=a.Bottom;}
   else{
    // Other Windows XP windows (Start): keep them inside the laptop panel, never across onto another display.
    Side cur;GetWindowRect(h,out cur);int w=(p.flags&1)==0?p.cx:cur.right-cur.left,ht=(p.flags&1)==0?p.cy:cur.bottom-cur.top;
    p.x=Math.Max(b.Left,Math.Min(p.x,b.Right-w));p.y=Math.Max(b.Top,Math.Min(p.y,b.Bottom-ht));
   }
   Marshal.StructureToPtr(p,lp,false);
  }
  return IntPtr.Zero;
 }
 void Guard(Window w){var src=System.Windows.Interop.HwndSource.FromHwnd(Hwnd(w));if(src!=null)src.AddHook(MonitorGuard);}
 void Front(){
  if(paused||closing||!Laptop())return;
  if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
  if(!IsActive)Activate();
 }
 void CreateBand(DockPanel stripBar){
  stripBar.Height=double.NaN;
  band=new Window{Title="Windows XP taskbar",ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None,
    ResizeMode=ResizeMode.NoResize,Topmost=true,WindowStartupLocation=WindowStartupLocation.Manual,
    Height=48,Width=800,Background=taskblue,UseLayoutRounding=true,SnapsToDevicePixels=true,Cursor=Cursor};
  AlignUI(band);band.Content=BandContent(stripBar);
  band.SourceInitialized+=(s,e)=>{Guard(band);var src=System.Windows.Interop.HwndSource.FromHwnd(Hwnd(band));if(src!=null)src.AddHook(BandHook);PlaceBand();};
  band.Closing+=(s,e)=>{if(!closing){e.Cancel=true;ShowNative();}};
  band.PreviewKeyDown+=(s,e)=>{
   if(e.Key==Key.Space&&Keyboard.Modifiers==ModifierKeys.Control){ToggleStart();e.Handled=true;return;}
   if(e.Key==Key.F6){Front();if(panel.IsVisible)address.Focus();e.Handled=true;return;}
   if(e.Key==Key.Escape){var o=Outside();if(!(o!=Hwnd(this)&&SetForegroundWindow(o)))Front();Log("ESC from XP bar to "+Describe(GetForegroundWindow()));e.Handled=true;}
  };
  watch.Tick+=(s,e)=>{CheckBar();SyncNativeBar();if(band.IsVisible)RefreshBin();SaverCheck();};
 }
 // Remember which window was in front just before a click on the XP bar, so Esc can hand focus back to it.
 IntPtr BandHook(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
  // WM_ACTIVATE: lParam names the window that just lost activation, i.e. the app the user was in before clicking the XP bar or Start.
  if(msg==0x21){var f=GetForegroundWindow();if(f!=IntPtr.Zero&&f!=Hwnd(band)&&f!=Hwnd(startWin)){lastOutside=f;lastOutsideAt=DateTime.Now;}}
  return IntPtr.Zero;
 }
 // The XP bar is drawn at its real 30 DIP height at the bottom of the taller Windows taskbar strip; the rest shows the wallpaper.
 // XP bar height in DIPs: XP is 30; this one is 13% taller at the owner's request (34). It grows up into the 48-DIP strip.
 static double BarH{get{return uiDpi==120?42*96.0/120:34;}}
 FrameworkElement BandContent(DockPanel stripBar){
  AlignUI(stripBar);stripBar.Height=BarH;
  var holder=new DockPanel{LastChildFill=true};DockIt(holder,stripBar,Dock.Bottom);
  ImageSource art=null;var lay=Content as DockPanel;if(lay!=null&&lay.Background is ImageBrush)art=((ImageBrush)lay.Background).ImageSource;
  var grass=art==null?(Brush)taskblue:new ImageBrush(art){Stretch=Stretch.Fill,Viewbox=new Rect(0,.975,1,.025)};if(grass.CanFreeze)grass.Freeze();
  holder.Children.Add(new Border{Background=grass});return holder;
 }
 [DllImport("user32.dll")]static extern IntPtr GetTopWindow(IntPtr w);
 [DllImport("user32.dll")]static extern bool IsWindow(IntPtr w);

 static readonly string[] shellParts={"Shell_TrayWnd","Shell_SecondaryTrayWnd","Windows.UI.Core.CoreWindow","XamlExplorerHostIslandWindow","TopLevelWindowForOverflowXamlIsland","NotifyIconOverflowWindow"};
 // Put the XP bar back above the Windows taskbar once, when the foreground app changes. No timer loop, no fight while the user is in the shell.
 // XP-only mode: while the XP bar is showing, the Windows 11 taskbar on the laptop is hidden (NativeBars.ShowWindow only; nothing is patched).
 // It comes back whenever the XP bar steps aside (minimize, full-screen, sleep) and on every exit, including crashes.
 static void RepairNativeAtStartup(){
  var file=Here("WindowsXP.log");if(!File.Exists(file))return;
  try{
   using(var guard=new Threading.Mutex(false,WindowsXPEntry.guardName)){
    try{if(!guard.WaitOne(0))return;}catch(Threading.AbandonedMutexException){}
    try{
     var last=File.ReadLines(file).LastOrDefault(l=>l.Contains("  NATIVE "));
     if(last!=null&&last.Contains("hidden")&&NativeBars.RevealLaptopBars())Log("NATIVE taskbar restored (startup recovery)");
    }finally{guard.ReleaseMutex();}
   }
  }catch(Exception ex){Log("STARTUP recovery unavailable "+ex.GetType().Name);}
 }
 static IntPtr hiddenTray;
 static readonly object trayLock=new object();
 static Process watcher;
 static Threading.EventWaitHandle barRestored,barReady;
 static DateTime readyDeadline,retryAfter;
 static void ReleaseWatcher(){
  if(barRestored!=null){barRestored.Set();barRestored.Dispose();barRestored=null;}
  if(barReady!=null){barReady.Dispose();barReady=null;}
  if(watcher!=null){watcher.Dispose();watcher=null;}
 }
 // Nonblocking handshake. The old event must disappear before we start a new
 // generation, so a fast minimize/restore can never clear a previous signal.
 bool ReadyToHide(){
  if(watcher!=null){
   if(!watcher.HasExited){
    if(barReady.WaitOne(0))return true;
    if(DateTime.UtcNow<readyDeadline)return false;
   }
   Log("WATCHDOG unavailable, releasing XP-only mode");
   RestoreNativeBar();retryAfter=DateTime.UtcNow.AddSeconds(5);return false;
  }
  if(DateTime.UtcNow<retryAfter)return false;
  try{
   bool created;
   var done=new Threading.EventWaitHandle(false,Threading.EventResetMode.ManualReset,WindowsXPEntry.restoredName,out created);
   if(!created){done.Dispose();return false;}
   barRestored=done;
   int pid;using(var self=Process.GetCurrentProcess())pid=self.Id;
   barReady=new Threading.EventWaitHandle(false,Threading.EventResetMode.ManualReset,WindowsXPEntry.ReadyName(pid));
   readyDeadline=DateTime.UtcNow.AddSeconds(6);
   watcher=Process.Start(new ProcessStartInfo(Here("WindowsXP.exe"),"--watchdog "+pid){
    UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=root});
   if(watcher==null)throw new InvalidOperationException();
   // Wake the UI once when armed, then the existing bar timer handles retries.
   Threading.ThreadPool.RegisterWaitForSingleObject(barReady,(state,timeout)=>{
    if(!timeout&&!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(SyncNativeBar));
   },null,6000,true);
  }catch(Exception ex){
   ReleaseWatcher();retryAfter=DateTime.UtcNow.AddSeconds(5);
   Log("WATCHDOG launch failed "+ex.GetType().Name);
  }
  return false;
 }
 void SyncNativeBar(){
  lock(trayLock){
   if(testing||closing||paused||WindowState==WindowState.Minimized||band==null||!band.IsVisible||File.Exists(Here("Keep-Windows-Taskbar.txt"))){
    RestoreNativeBar();return;
   }
   var t=NativeBars.FindWindow("Shell_TrayWnd",null);
   if(t==IntPtr.Zero||NativeBars.MonitorFromWindow(t,2)!=NativeBars.MonitorFromWindow(Hwnd(band),2)){RestoreNativeBar();return;}
   if(!ReadyToHide())return;
   if(hiddenTray!=t){
    hiddenTray=t;
    Log(NativeBars.IsWindowVisible(t)?"NATIVE taskbar hidden (XP-only mode)":"NATIVE taskbar was already hidden, will restore on exit");
   }
   if(NativeBars.IsWindowVisible(t))NativeBars.ShowWindow(t,0);
  }
 }
 static void RestoreNativeBar(){
  lock(trayLock){
   if(hiddenTray!=IntPtr.Zero){
    if(!NativeBars.RevealLaptopBars(hiddenTray))return; // Keep recovery armed until Explorer is ready.
    Log("NATIVE taskbar restored");hiddenTray=IntPtr.Zero;
   }
   ReleaseWatcher();
  }
 }
 void RaiseBand(IntPtr fore){
  var h=Hwnd(band);if(h==IntPtr.Zero||band==null||!band.IsVisible||paused)return;
  if(fore!=IntPtr.Zero&&Array.IndexOf(shellParts,NativeBars.ClassOf(fore))>=0)return;
  var mon=NativeBars.MonitorFromWindow(h,2);
  for(var w=GetTopWindow(IntPtr.Zero);w!=IntPtr.Zero;w=GetWindow(w,2)){
   if(w==h)return;
   if(!NativeBars.IsWindowVisible(w))continue;
   string c=NativeBars.ClassOf(w);
   if((c=="Shell_TrayWnd"||c=="Shell_SecondaryTrayWnd")&&NativeBars.MonitorFromWindow(w,2)==mon){SetWindowPos(h,new IntPtr(-1),0,0,0,0,0x13);Log("RAISE XP bar above the Windows taskbar");return;}
  }
 }
 void PlaceBand(){
  if(paused||closing||band==null||positioning)return;
  var dest=LaptopScreen();if(dest==null){SuspendPanel();return;}
  var a=dest.WorkingArea;var r=dest.Bounds;
  int height=r.Bottom-a.Bottom;
  if(height<20||height>164){if(band.IsVisible)band.Hide();return;}
  if(Hwnd(band)==IntPtr.Zero)return;
  positioning=true;
  try{
   if(!SetWindowPos(Hwnd(band),IntPtr.Zero,r.Left,a.Bottom,r.Width,height,0x14))SuspendPanel();
  }finally{positioning=false;}
 }
 bool FullScreen(IntPtr fore){
  if(fore==IntPtr.Zero||fore==Hwnd(this)||fore==Hwnd(band)||IsIconic(fore))return false;
  if(NativeBars.MonitorFromWindow(fore,2)!=NativeBars.MonitorFromWindow(Hwnd(this),2))return false;
  var name=new StringBuilder(128);NativeBars.GetClassName(fore,name,128);
  string t=name.ToString();
  if(t=="WorkerW"||t=="Progman"||t=="Shell_TrayWnd")return false;
  Side r;if(!GetWindowRect(fore,out r))return false;
  var panelScreen=LaptopScreen();if(panelScreen==null)return true;
  var screen=panelScreen.Bounds;
  return r.left<=screen.Left&&r.top<=screen.Top&&r.right>=screen.Right&&r.bottom>=screen.Bottom;
 }
 void CheckBar(){
  if(band==null||closing||paused)return;
  if(WindowState==WindowState.Minimized){RestoreNativeBar();if(band.IsVisible){band.Hide();Log("HIDE XP bar while minimized");}return;}
  IntPtr fore=GetForegroundWindow();
  if(FullScreen(fore)){RestoreNativeBar();if(band.IsVisible){band.Hide();Log("HIDE XP bar for full-screen app");}return;}
  if(!band.IsVisible){
   if(splashUp||saver!=null)return;
   var scr=LaptopScreen();if(scr==null){SuspendPanel();return;}
   var a=scr.WorkingArea;int gap=scr.Bounds.Bottom-a.Bottom;
   if(gap<20||gap>164)return;
   if(Hwnd(band)==IntPtr.Zero){band.Left=a.Left;band.Top=a.Bottom;new System.Windows.Interop.WindowInteropHelper(band).EnsureHandle();}
   PlaceBand();if(paused)return;
   band.Show();PlaceBand();Cover(Hwnd(band),false);
   Log("SHOW XP bar in reserved laptop strip "+scr.Bounds.Width+" x "+gap);
   RaiseBand(fore);
  }
  if(fore!=recentFront&&fore!=Hwnd(band)&&fore!=Hwnd(startWin)){recentFront=fore;RaiseBand(fore);ExternalTasks();}
 }
 void SetUpDesk(){
  try{Cursor=ArrowCursor();}catch(ArgumentException){Cursor=Cursors.Arrow;}
  var wall=WallBrush(null);wall.Freeze();
  var barBg=ArtBrush("Taskbar-Background.png",taskblue);
  var layout=new DockPanel{Background=wall};AlignUI(layout);Content=layout;var bar=barPanel=new DockPanel{Height=BarH,Background=barBg};AlignUI(bar);if(testing)DockIt(layout,bar,Dock.Bottom);else CreateBand(bar);
  var sbImg=TryArtPng("Start-Button.png");
  if(sbImg!=null){
   var sbBrush=new ImageBrush(sbImg){Stretch=Stretch.Fill};sbBrush.Freeze();
   // The 120 x 42 artwork already includes the word at x=38. Keep the arch
   // transparent and put the 28 px flag at (7,7) on the 120 DPI panel.
   var sbHov=TryArtPng("Start-Button-Hover.png");var sbPrs=TryArtPng("Start-Button-Pressed.png");
   var hovBrush=sbHov==null?sbBrush:new ImageBrush(sbHov){Stretch=Stretch.Fill};var prsBrush=sbPrs==null?sbBrush:new ImageBrush(sbPrs){Stretch=Stretch.Fill};
   var flagArt=TryArtPng(uiDpi<=96?"Start-Logo-20.png":"Start-Logo-28.png")??SizedArt("Start-Logo",22);
   double logoSize=uiDpi<=96?20:22.4;
   var fi=new Im{Source=flagArt,Width=logoSize,Height=logoSize,Stretch=Stretch.Fill,HorizontalAlignment=H.Left,VerticalAlignment=V.Center,Margin=new Thickness(uiDpi<=96?6:5.6,0,0,0)};
   startButton=Box(fi,sbBrush);startButton.Width=96;startButton.Height=BarH;
   var sbRef=startButton;bool sbDown=false;
   sbRef.MouseEnter+=(s,e)=>{if(!sbDown)sbRef.Background=hovBrush;};sbRef.MouseLeave+=(s,e)=>{sbDown=false;sbRef.Background=sbBrush;};
   sbRef.PreviewMouseLeftButtonDown+=(s,e)=>{sbDown=true;sbRef.Background=prsBrush;};sbRef.PreviewMouseLeftButtonUp+=(s,e)=>{sbDown=false;sbRef.Background=sbRef.IsMouseOver?hovBrush:sbBrush;};
   RenderOptions.SetBitmapScalingMode(startButton,BitmapScalingMode.HighQuality);
  }else{
   var startrow=Line();startrow.Children.Add(Flag());var st=T("start",19,white,true);st.FontFamily=new FontFamily("Franklin Gothic Medium,Arial");st.FontStyle=FontStyles.Italic;st.Effect=Shadow(1,1,.95);startrow.Children.Add(st);
   startButton=Box(startrow,G("328235:0","83C580:0.09","4BAC4A:0.21","399538:0.54","319531:0.83","17621C:1"));startButton.Padding=new Thickness(9,0,14,0);startButton.Width=97;startButton.CornerRadius=new CornerRadius(0,10,10,0);startButton.BorderBrush=B("186020");startButton.BorderThickness=new Thickness(0,0,2,1);
  }
  startKey=Cmd(startButton,"Start (Ctrl+Space)",ToggleStart);
  DockIt(bar,startKey,Dock.Left);
  var quick=Line();quick.Margin=new Thickness(6,0,5,0);
  Action<string,int,string,Action> add=(name,n,tip,fn)=>{
   var art=SizedArt("QuickLaunch-"+name,16,false);
   var b=Box(art==null?ArtIcon(n,16):IconIm(art,16),clear,4);b.ToolTip=tip;
   b.MouseEnter+=(s,e)=>b.Background=B("503A99FF");b.MouseLeave+=(s,e)=>b.Background=clear;
   quick.Children.Add(Cmd(b,tip,fn));
  };
  add("ShowDesktop",0,"Show Windows XP desktop",()=>{Front();HideStart();panel.Visibility=Visibility.Collapsed;});
  add("Internet",4,"Internet",()=>Browser());
  add("MyDocuments",12,"My Documents",()=>Dir(docs));
  add("MyComputer",0,Home,()=>Nav(Home));
  add("Claude",13,"Claude",()=>Place(@"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude"));
  var gripArt=TryArtPng("QuickLaunch-Grip.png");
  if(gripArt!=null){
   quick.Children.Insert(0,new Im{Source=gripArt,Width=3,Height=18,Margin=new Thickness(0,0,5,0)});
   quick.Children.Add(new Im{Source=gripArt,Width=3,Height=18,Margin=new Thickness(5,0,0,0)});
  }
  DockIt(bar,quick,Dock.Left);
  var tray=Line();tray.Margin=new Thickness(7,0,11,0);
  var chev=TrayGlyph(false,false);var chevHover=TrayGlyph(false,true);
  var ci=IconIm(chev,16);var back=Box(ci,clear);back.Margin=new Thickness(0,0,8,0);
  back.ToolTip="Show hidden icons (Windows tray)";
  back.MouseEnter+=(s1,e1)=>ci.Source=chevHover;back.MouseLeave+=(s1,e1)=>ci.Source=chev;
  tray.Children.Add(Cmd(back,"Show Windows taskbar and security tray",ShowNative));
  var exit=Box(IconIm(TrayGlyph(true,false),16),clear);exit.ToolTip="Windows XP help and controls";tray.Children.Add(Cmd(exit,"Help and Support",()=>Nav("@help")));
  tray.Children.Add(WifiIcon());
  time=T("",11,white);time.Margin=new Thickness(8,0,0,0);tray.Children.Add(time);
  var trayBg=ArtBrush("Tray-Background.png",G("0C59B9:0.01","139EE9:0.06","18B5F2:0.10","139BEB:0.14","1290E8:0.19","0D8DEA:0.63","0D9FF1:0.81","0F9EED:0.88","119BE9:0.91","1392E2:0.94","137ED7:0.97","095BC9:1"));
  var tb=Box(tray,trayBg);
  var divImg=TryArtPng("Tray-Divider.png");
  if(divImg!=null){
   tb.Background=clear;
   var trayHost=new DockPanel{Background=trayBg};
   var div=new Im{Source=divImg,Width=3,Height=BarH,Stretch=Stretch.Fill};
   RenderOptions.SetBitmapScalingMode(div,BitmapScalingMode.HighQuality);
   DockIt(trayHost,div,Dock.Left);trayHost.Children.Add(tb);DockIt(bar,trayHost,Dock.Right);
  }else{
   tb.BorderThickness=new Thickness(1,0,0,0);tb.BorderBrush=B("1042AF");DockIt(bar,tb,Dock.Right);
  }
  var tasks=new DockPanel{ClipToBounds=true};var trow=Line();taskIcon=ArtIcon(0,17);taskText=T(Home,11,white);taskText.Width=120;taskText.Margin=new Thickness(6,0,0,0);trow.Children.Add(taskIcon);trow.Children.Add(taskText);task=MakeTaskButton(trow,true,new Thickness(7,0,7,0));taskKey=Cmd(task,"Show or minimize folder window",()=>{bool active=IsActive;Front();HideStart();panel.Visibility=panel.IsVisible&&active?Visibility.Collapsed:Visibility.Visible;});DockIt(tasks,taskKey,Dock.Left);tasks.Children.Add(windows);bar.Children.Add(tasks);KeyboardNavigation.SetTabNavigation(bar,KeyboardNavigationMode.Continue);
  layout.Children.Add(stage);desk.Background=clear;stage.Children.Add(desk);if(!testing)MakeHelper();
#if GITHUB_BUILD
  // A desktop layer behind the icons and windows, outside the taskbar.
  var credit=new TextBlock{Text=Credit,FontFamily=new FontFamily("Tahoma"),FontSize=8.0*96/72,
   Foreground=Brushes.White,Opacity=.70,Effect=Shadow(1,2,.85),IsHitTestVisible=false,
   HorizontalAlignment=H.Right,VerticalAlignment=V.Bottom,Margin=new Thickness(0,0,12,9)};
  stage.Children.Insert(0,credit);
#endif
  DesktopLink("My Documents",1,0,()=>Dir(docs),"MyDocuments");
  DesktopLink(Home,0,1,()=>Nav(Home),"MyComputer");
  DesktopLink("My Network Places",2,2,()=>Place("shell:NetworkPlacesFolder"),"Network");
  DesktopLink("Recycle Bin",3,3,()=>Place("shell:RecycleBinFolder"),"Recycle");
  DesktopLink("Internet",4,4,()=>Browser(),"Internet");
  DesktopLink("Windows XP",0,5,()=>Nav("@plan"),shortcut:true);
  DesktopLink("Pinball",12,6,()=>PinballGame.Open(this,root),"Pinball",true);
  DesktopLink("Solitaire",12,7,()=>SolitaireGame.Open(this),"Solitaire",true);
  bool spades=File.Exists(SpadesPath);
  if(spades)DesktopLink("Spades",12,8,LaunchSpades,shortcut:true);
  DesktopLink("Claude",13,spades?9:8,()=>Place(@"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude"),shortcut:true);
  var monitor=testing?null:LaptopScreen();PaintDesktop(monitor==null?96:monitor.Dpi,false);
  if(!testing){
   DpiChanged+=(s,e)=>PaintDesktop((int)Math.Round(e.NewDpi.PixelsPerInchX),binFull);
   Loaded+=(s,e)=>RefreshBin();Activated+=(s,e)=>RefreshBin();
  }
  var cm=new ContextMenu();cm.Items.Add(MI("_My Computer",()=>Nav(Home),0));cm.Items.Add(MI("_Makeover plan",()=>Nav("@plan"),13));cm.Items.Add(MI("_Help",()=>Nav("@help"),11));cm.Items.Add(new Separator());cm.Items.Add(MI("Show _Windows desktop",ShowNative));cm.Items.Add(MI("E_xit Windows XP",ConfirmExit));desk.ContextMenu=cm;
  Frame();StartMenu();var actions=new ContextMenu();actions.Items.Add(MI("Show the Windows desktop",ShowNative,0));actions.Items.Add(MI("Exit Windows XP",ConfirmExit));bar.ContextMenu=actions;
  PreviewMouseDown+=(s,e)=>{if(!start.IsMouseOver&&!startKey.IsMouseOver)HideStart();};
  if(testing)Deactivated+=(s,e)=>HideStart();timer.Interval=TimeSpan.FromSeconds(10);timer.Tick+=(s,e)=>Tick();Tick();timer.Start();
 }
 readonly UniformGrid windows=new UniformGrid{Rows=1,HorizontalAlignment=H.Left};



 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr w);
 [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr w,uint cmd);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr w,int index);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr w,StringBuilder title,int limit);


 [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr w,int attribute,out int value,int size);
 bool LocalTask(IntPtr w,IntPtr own){
  if(w==own||w==Hwnd(band)||!NativeBars.IsWindowVisible(w)||(GetWindowLong(w,-20)&0x80)!=0||GetWindow(w,4)!=IntPtr.Zero)return false;
  int hidden;if(DwmGetWindowAttribute(w,14,out hidden,4)==0&&hidden!=0)return false;
  if(NativeBars.MonitorFromWindow(w,2)!=NativeBars.MonitorFromWindow(own,2))return false;
  var b=new StringBuilder(128);NativeBars.GetClassName(w,b,128);string type=b.ToString();
  return type!="Shell_TrayWnd"&&type!="Progman"&&type!="WorkerW"&&type!="Shell_SecondaryTrayWnd"&&type!="Windows.UI.Core.CoreWindow";
 }
 void ExternalTasks(){
  if(testing||paused||closing||!IsLoaded||WindowState==WindowState.Minimized)return;
  var own=new System.Windows.Interop.WindowInteropHelper(this).Handle;
  if(own==IntPtr.Zero||!Laptop())return;
  var rows=new List<KeyValuePair<IntPtr,string>>();
  NativeBars.EnumWindows((w,z)=>{
   if(LocalTask(w,own)){var label=new StringBuilder(240);if(GetWindowText(w,label,240)>0&&label.ToString()!="Windows XP Makeover"&&label.ToString()!="Program Manager")rows.Add(new KeyValuePair<IntPtr,string>(w,label.ToString()));}
   return true;
  },IntPtr.Zero);
  int limit=Math.Max(1,(int)((ActualWidth-580)/84));
  // Rebuild task buttons only when the set of windows, their titles or the active one changes, so keyboard focus on a button survives.
  var activeTask=recentFront;
  string sig=limit+"|"+activeTask+"|"+String.Join("|",rows.Select(x=>x.Key+":"+x.Value));
  if(sig==tasksSig)return;tasksSig=sig;
  windows.Children.Clear();
  Action<IntPtr> switchTo=w=>{HideStart();if(!LocalTask(w,own)||!Laptop()){ExternalTasks();return;}if(IsIconic(w))NativeBars.ShowWindow(w,9);if(!SetForegroundWindow(w)){Log("Windows declined a requested task switch");time.ToolTip="Windows declined this switch. Use Alt+Tab.";}};
  foreach(var kv in rows.Take(limit)){
   string label=kv.Value;IntPtr id=kv.Key;string lo=label.ToLowerInvariant();
   int idx=lo.Contains("chrome")||lo.Contains("edge")||lo.Contains("firefox")?4:lo.Contains("paint")?14:lo.Contains("notepad")?13:lo.Contains("explorer")?12:0;
   var r=new DockPanel();var taskImg=ArtIcon(idx,16);taskImg.Margin=new Thickness(0,0,4,0);DockIt(r,taskImg,Dock.Left);r.Children.Add(T(label,11,white));
   var b=MakeTaskButton(r,id==activeTask,new Thickness(5,0,4,0));b.Margin=new Thickness(1,3,0,2);
   windows.Children.Add(Cmd(b,label,()=>switchTo(id)));
  }
  if(rows.Count>limit){
   var more=Box(T(" More  ▾ ",11,white),B("3171D8"));more.Margin=new Thickness(2,3,0,2);
   windows.Children.Add(Cmd(more,"More windows",()=>{var m=new ContextMenu{PlacementTarget=more,Placement=PlacementMode.Top};foreach(var kv in rows.Skip(limit)){var item=kv;m.Items.Add(MI(item.Value.Replace("_","__"),()=>switchTo(item.Key)));}m.IsOpen=true;}));
  }
  windows.Width=Math.Max(0,Math.Min(windows.Children.Count*157,ActualWidth-560));
 }
 // XP-style wireless tray icon and notification balloon. Reads Windows' own "netsh wlan show interfaces" every 15 s off the UI thread; changes nothing.
 Border wifiBox;Canvas wifiArt;Im wifiImg;string wifiSig="";bool wifiBusy;Popup balloon;DispatcherTimer wifiTimer,balloonTimer;
 FrameworkElement WifiIcon(){
  wifiArt=new Canvas{Width=16,Height=16};wifiImg=new Im{Width=16,Height=16,Visibility=Visibility.Collapsed};RenderOptions.SetBitmapScalingMode(wifiImg,BitmapScalingMode.HighQuality);
  var g=new Grid{Width=16,Height=16};g.Children.Add(wifiArt);g.Children.Add(wifiImg);
  wifiBox=Box(g,clear);wifiBox.Margin=new Thickness(6,0,1,0);wifiBox.VerticalAlignment=V.Center;wifiBox.ToolTip="Wireless Network Connection";
  DrawWifi(testing?4:0,!testing);
  if(!testing){wifiTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(15)};wifiTimer.Tick+=(s,e)=>PollWifi(false);wifiTimer.Start();Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>PollWifi(false)));}
  return Cmd(wifiBox,"Wireless Network Connection",()=>PollWifi(true));
 }
 void DrawWifi(int level,bool off){
  var art=SizedArt(off?"Wifi-Off":"Wifi-"+level,16);
  if(art!=null){wifiImg.Source=art;wifiImg.Visibility=Visibility.Visible;wifiArt.Visibility=Visibility.Collapsed;return;}
  wifiImg.Visibility=Visibility.Collapsed;wifiArt.Visibility=Visibility.Visible;wifiArt.Children.Clear();
  for(int i=0;i<4;i++){
   int h=4+i*3;var bar=new System.Windows.Shapes.Rectangle{Width=3,Height=h,Stroke=B("0A246A"),StrokeThickness=.8,Fill=(!off&&i<level)?(Brush)G("FFFFFF","C8E6C9"):B("50FFFFFF")};
   Canvas.SetLeft(bar,1+i*4);Canvas.SetTop(bar,15-h);wifiArt.Children.Add(bar);
  }
  if(off){var x=new System.Windows.Shapes.Path{Data=Geometry.Parse("M8,8 L15,15 M15,8 L8,15"),Stroke=B("E8231A"),StrokeThickness=2.2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};wifiArt.Children.Add(x);}
 }
 void PollWifi(bool show){
  if(wifiBusy||closing)return;wifiBusy=true;
  Task.Factory.StartNew(()=>{
   string state="",ssid="",signal="",rate="";bool wifi=false;
   try{
    var psi=new ProcessStartInfo("netsh","wlan show interfaces"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};
    using(var pr=Process.Start(psi)){string text=pr.StandardOutput.ReadToEnd();pr.WaitForExit(5000);
     foreach(var raw in text.Split('\n')){var m=System.Text.RegularExpressions.Regex.Match(raw,@"^\s*(State|SSID|Signal|Receive rate \(Mbps\))\s*:\s*(.+?)\s*$");if(!m.Success)continue;wifi=true;
      switch(m.Groups[1].Value){case "State":state=m.Groups[2].Value;break;case "SSID":ssid=m.Groups[2].Value;break;case "Signal":signal=m.Groups[2].Value;break;default:rate=m.Groups[2].Value;break;}}}
   }catch{}
   bool wired=!wifi&&System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
   return new[]{state,ssid,signal,rate,wifi?"1":"",wired?"1":""};
  }).ContinueWith(t=>Dispatcher.BeginInvoke(new Action(()=>{wifiBusy=false;if(!closing&&t.Status==TaskStatus.RanToCompletion)ApplyWifi(t.Result,show);})));
 }
 void ApplyWifi(string[] r,bool show){
  bool connected=r[0].Equals("connected",StringComparison.OrdinalIgnoreCase);int pct=0;int.TryParse(r[2].TrimEnd('%'),out pct);
  int level=!connected?0:pct>=80?4:pct>=60?3:pct>=40?2:pct>=20?1:0;
  string strength=pct>=80?"Excellent":pct>=60?"Very good":pct>=40?"Good":pct>=20?"Low":"Very low";
  string speed=r[3]==""?"":(Math.Round(double.Parse(r[3],CultureInfo.InvariantCulture))+" Mbps");
  string title,body;
  if(r[4]==""){DrawWifi(0,r[5]=="");title=r[5]=="1"?"Local Area Connection is connected":"Network cable unplugged";body=r[5]=="1"?"Status: Connected":"A network cable is unplugged and no wireless network is available.";}
  else if(connected){DrawWifi(level,false);title="Wireless Network Connection is now connected";body="Connected to: "+r[1]+"\nSignal Strength: "+strength+(speed==""?"":"\nSpeed: "+speed);}
  else{DrawWifi(0,true);title="Wireless Network Connection unavailable";body="You are not connected to a wireless network."+(r[0]==""?"":"\nStatus: "+r[0]);}
  wifiBox.ToolTip=(r[4]==""?"Local Area Connection":"Wireless Network Connection"+(connected?" ("+r[1]+")":""))+(connected?"\nSpeed: "+speed+"\nSignal Strength: "+strength:"\n"+(r[4]==""&&r[5]=="1"?"Connected":"Not connected"));
  string sig=r[4]+r[5]+connected+r[1];bool changed=wifiSig!=""&&sig!=wifiSig;wifiSig=sig;
  if(show||changed){Log("NETWORK "+title);Balloon(title,body);}
 }
 void Balloon(string title,string body){
  if(paused||band==null||!band.IsVisible)return;
  if(balloon==null){balloon=new Popup{PlacementTarget=wifiBox,Placement=PlacementMode.Top,AllowsTransparency=true,StaysOpen=true,PopupAnimation=PopupAnimation.Fade,HorizontalOffset=-236,VerticalOffset=-4};
   balloonTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(7)};balloonTimer.Tick+=(s,e)=>{balloonTimer.Stop();balloon.IsOpen=false;};}
  var head=new DockPanel();var x=T("×",13,Brushes.Black,true);x.Cursor=Cursors.Hand;x.MouseLeftButtonUp+=(s,e)=>balloon.IsOpen=false;DockIt(head,x,Dock.Right);
  var icon=new Grid{Width=16,Height=16,Margin=new Thickness(0,0,6,0)};var copy=new Canvas{Width=16,Height=16};foreach(UIElement c in wifiArt.Children){var rc=c as System.Windows.Shapes.Rectangle;if(rc!=null){var n=new System.Windows.Shapes.Rectangle{Width=rc.Width,Height=rc.Height,Stroke=rc.Stroke,StrokeThickness=rc.StrokeThickness,Fill=rc.Fill==null?null:(rc.Fill.Opacity<1?B("C0C0C0"):B("2E9E3B"))};Canvas.SetLeft(n,Canvas.GetLeft(rc));Canvas.SetTop(n,Canvas.GetTop(rc));copy.Children.Add(n);}}icon.Children.Add(copy);
  DockIt(head,icon,Dock.Left);var tt=T(title,11,Brushes.Black,true);tt.TextWrapping=TextWrapping.Wrap;head.Children.Add(tt);
  var stack=new StackPanel{Width=250};stack.Children.Add(head);var bt=T(body,11,Brushes.Black);bt.TextWrapping=TextWrapping.Wrap;bt.Margin=new Thickness(22,4,0,0);stack.Children.Add(bt);
  balloon.Child=new Border{Child=stack,Background=B("FFFFE1"),BorderBrush=Brushes.Black,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(9,7,9,9),Effect=Shadow(2,4,.35)};
  TextOptions.SetTextFormattingMode(balloon.Child,TextFormattingMode.Display);
  balloon.IsOpen=false;balloon.IsOpen=true;balloonTimer.Stop();balloonTimer.Start();
 }
 // XP-style logo screen saver (original art): after 10 idle minutes the logo fades to a new spot on black every 8 s.
 // Any key or mouse movement closes it. Windows' own lock and sleep timers are not changed.
 [StructLayout(LayoutKind.Sequential)]struct LASTINPUTINFO{public uint cbSize;public uint dwTime;}
 [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
 Window saver;uint saverInput;
 static double IdleSeconds(out uint last){var i=new LASTINPUTINFO();i.cbSize=(uint)Marshal.SizeOf(i);last=0;if(!GetLastInputInfo(ref i))return 0;last=i.dwTime;return unchecked((uint)Environment.TickCount-i.dwTime)/1000.0;}
 void SaverCheck(){
  if(testing||closing)return;uint last;double idle=IdleSeconds(out last);
  if(saver!=null){if(last!=saverInput){saver.Close();}return;}
  if(SaverMode()=="none")return;
  double wait=600;try{var f=Here("Screensaver-Minutes.txt");if(File.Exists(f))wait=Math.Max(1,double.Parse(File.ReadAllText(f).Trim(),CultureInfo.InvariantCulture))*60;}catch{}
  if(idle<wait||paused||splashUp||FullScreen(GetForegroundWindow()))return;
  StartSaver(last);
 }
 static string SaverMode(){try{var f=Here("Screensaver.txt");if(File.Exists(f))return File.ReadAllText(f).Trim().ToLowerInvariant();}catch{}return "logo";}
 static readonly string[][] saverModes={new[]{"logo","Windows XP","The logo fades to a new spot"},new[]{"starfield","Starfield","Flying through space"},new[]{"mystify","Mystify","Bouncing colored lines"},new[]{"beziers","Beziers","Flowing curves"},new[]{"marquee","Marquee","Scrolling text"},new[]{"slideshow","My Pictures Slideshow","Your pictures, one by one"},new[]{"blank","Blank","A black screen"},new[]{"none","(None)","No screen saver"}};
 void StartSaver(uint last){StartSaver(last,SaverMode());}
 // Close on any key, click or real mouse movement; a separate normal-priority timer also watches system input.
 void WireSaverExit(){
  var w=saver;Point? first=null;
  Action end=()=>{if(saver==w&&w!=null)w.Close();};
  w.KeyDown+=(s,e)=>end();w.MouseDown+=(s,e)=>end();
  w.MouseMove+=(s,e)=>{var p=e.GetPosition(w);if(first==null){first=p;return;}if(Math.Abs(p.X-first.Value.X)+Math.Abs(p.Y-first.Value.Y)>6)end();};
  var guard=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(250)};
  DateTime opened=DateTime.Now;guard.Tick+=(s,e)=>{if(saver!=w){guard.Stop();return;}uint l;IdleSeconds(out l);if(l!=saverInput&&(DateTime.Now-opened).TotalMilliseconds>700)end();};
  w.Closed+=(s,e)=>guard.Stop();guard.Start();
 }
 void StartSaver(uint last,string mode){
  saverInput=last;var root=new Canvas{Background=Brushes.Black,ClipToBounds=true};
  if(mode!="logo"){
   double SW=SystemParameters.PrimaryScreenWidth,SH=SystemParameters.PrimaryScreenHeight;var rnd0=new Random();
   saver=new Window{Title="Windows XP screen saver",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,Content=root,Background=Brushes.Black,Left=0,Top=0,Width=SW,Height=SH,Cursor=Cursors.None};
   var frame=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(30)};Action step=null;
   if(mode=="starfield"){
    int n=260;var sx=new double[n];var sy=new double[n];var sz=new double[n];var dots=new System.Windows.Shapes.Rectangle[n];
    for(int i=0;i<n;i++){sx[i]=rnd0.NextDouble()*2-1;sy[i]=rnd0.NextDouble()*2-1;sz[i]=rnd0.NextDouble();dots[i]=new System.Windows.Shapes.Rectangle{Fill=Brushes.White};root.Children.Add(dots[i]);}
    step=()=>{for(int i=0;i<n;i++){sz[i]-=.012;if(sz[i]<=.02){sx[i]=rnd0.NextDouble()*2-1;sy[i]=rnd0.NextDouble()*2-1;sz[i]=1;}double px=SW/2+sx[i]/sz[i]*SW/4,py=SH/2+sy[i]/sz[i]*SH/4,d=Math.Max(1,3*(1-sz[i]));dots[i].Width=d;dots[i].Height=d;dots[i].Opacity=Math.Min(1,1.3-sz[i]);Canvas.SetLeft(dots[i],px);Canvas.SetTop(dots[i],py);}};
   }else if(mode=="mystify"||mode=="beziers"){
    bool bez=mode=="beziers";int shapes=2,pts=4,trail=bez?10:7;
    var px=new double[shapes,pts];var py=new double[shapes,pts];var vx=new double[shapes,pts];var vy=new double[shapes,pts];
    var lines=new System.Windows.Shapes.Path[shapes,trail];double hue=rnd0.Next(360);
    for(int a=0;a<shapes;a++){for(int k=0;k<pts;k++){px[a,k]=rnd0.NextDouble()*SW;py[a,k]=rnd0.NextDouble()*SH;vx[a,k]=(rnd0.NextDouble()*2-1)*7+(rnd0.Next(2)==0?-3:3);vy[a,k]=(rnd0.NextDouble()*2-1)*7+(rnd0.Next(2)==0?-3:3);}
     for(int t=0;t<trail;t++){lines[a,t]=new System.Windows.Shapes.Path{StrokeThickness=1.4};root.Children.Add(lines[a,t]);}}
    int head=0;
    step=()=>{hue=(hue+.6)%360;
     for(int a=0;a<shapes;a++){
      for(int k=0;k<pts;k++){px[a,k]+=vx[a,k];py[a,k]+=vy[a,k];if(px[a,k]<0||px[a,k]>SW)vx[a,k]=-vx[a,k];if(py[a,k]<0||py[a,k]>SH)vy[a,k]=-vy[a,k];}
      var fig=new PathFigure{StartPoint=new Point(px[a,0],py[a,0]),IsClosed=!bez};
      if(bez)fig.Segments.Add(new BezierSegment(new Point(px[a,1],py[a,1]),new Point(px[a,2],py[a,2]),new Point(px[a,3],py[a,3]),true));
      else for(int k=1;k<pts;k++)fig.Segments.Add(new LineSegment(new Point(px[a,k],py[a,k]),true));
      var geo=new PathGeometry();geo.Figures.Add(fig);geo.Freeze();
      var c=Hsv((hue+a*150)%360);var br=new SolidColorBrush(c);br.Freeze();lines[a,head].Data=geo;lines[a,head].Stroke=br;
      for(int t=0;t<trail;t++)lines[a,t].Opacity=1-((head-t+trail)%trail)/(double)trail*.85;
     }
     head=(head+1)%trail;};
   }else if(mode=="marquee"){
    var mt=T("Windows XP",64,white,false);mt.FontFamily=new FontFamily("Times New Roman");root.Children.Add(mt);double x=SW;double y=rnd0.NextDouble()*(SH-120);
    Action recolor=()=>{mt.Foreground=new SolidColorBrush(Hsv(rnd0.Next(360)));};recolor();Canvas.SetTop(mt,y);
    step=()=>{x-=6;mt.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));if(x<-mt.DesiredSize.Width){x=SW;y=rnd0.NextDouble()*(SH-120);Canvas.SetTop(mt,y);recolor();}Canvas.SetLeft(mt,x);};
   }else if(mode=="slideshow"){
    var files=new List<string>();try{files=Directory.EnumerateFiles(pictures,"*.*",SearchOption.AllDirectories).Where(f=>new[]{".jpg",".jpeg",".png",".bmp",".gif"}.Contains(Path.GetExtension(f).ToLowerInvariant())).Take(400).ToList();}catch{}
    var img=new Im{Stretch=Stretch.Uniform,Width=SW*.8,Height=SH*.8};root.Children.Add(img);int tick=0;
    Action next=()=>{if(files.Count==0){img.Source=TryArtPng("Boot-Logo.png");}else{try{var bi=new BitmapImage();bi.BeginInit();bi.CacheOption=BitmapCacheOption.OnLoad;bi.DecodePixelWidth=(int)SW;bi.UriSource=new Uri(files[rnd0.Next(files.Count)]);bi.EndInit();bi.Freeze();img.Source=bi;}catch{}}
     Canvas.SetLeft(img,rnd0.NextDouble()*SW*.2);Canvas.SetTop(img,rnd0.NextDouble()*SH*.2);img.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(800)));};
    next();step=()=>{if(++tick%200==0)next();};
   }
   if(step!=null)frame.Tick+=(s,e)=>step();
   saver.Loaded+=(s,e)=>{SetWindowPos(new System.Windows.Interop.WindowInteropHelper(saver).Handle,new IntPtr(-1),0,0,0,0,0x13);frame.Start();};
   saver.Closed+=(s,e)=>{frame.Stop();saver=null;Log("SAVER closed");if(band!=null)PlaceBand();};
   WireSaverExit();saver.Show();if(band!=null&&band.IsVisible)band.Hide();Log("SAVER started "+mode);return;
  }
  var art=new StackPanel{Orientation=R.Horizontal};var lsrc=TryArtPng("Boot-Logo.png")??TryArtPng("Start-Logo.png");if(lsrc!=null)art.Children.Add(new Im{Source=lsrc,Width=96,Height=96});
  var w1=T("Windows",44,white,true);w1.FontFamily=new FontFamily("Franklin Gothic Medium");w1.VerticalAlignment=V.Center;w1.Margin=new Thickness(12,0,0,0);var w2=T("xp",26,B("FF6A00"),true);w2.FontFamily=new FontFamily("Franklin Gothic Medium");w2.VerticalAlignment=V.Top;w2.Margin=new Thickness(3,18,0,0);
  art.Children.Add(w1);art.Children.Add(w2);art.Opacity=0;root.Children.Add(art);
  saver=new Window{Title="Windows XP screen saver",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,Content=root,Background=Brushes.Black,Left=0,Top=0,Width=SystemParameters.PrimaryScreenWidth,Height=SystemParameters.PrimaryScreenHeight,Cursor=Cursors.None};
  var rnd=new Random();var hop=new DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};
  Action move=()=>{art.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));double W=Math.Max(0,saver.Width-art.DesiredSize.Width-40),Hh=Math.Max(0,saver.Height-art.DesiredSize.Height-40);
   var fadeOut=new System.Windows.Media.Animation.DoubleAnimation(0,TimeSpan.FromMilliseconds(700));
   fadeOut.Completed+=(s,e)=>{Canvas.SetLeft(art,20+rnd.NextDouble()*W);Canvas.SetTop(art,20+rnd.NextDouble()*Hh);art.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(1,TimeSpan.FromMilliseconds(900)));};
   art.BeginAnimation(OpacityProperty,fadeOut);};
  hop.Tick+=(s,e)=>move();
  saver.Loaded+=(s,e)=>{SetWindowPos(new System.Windows.Interop.WindowInteropHelper(saver).Handle,new IntPtr(-1),0,0,0,0,0x13);move();hop.Start();};
  saver.Closed+=(s,e)=>{hop.Stop();saver=null;Log("SAVER closed");if(band!=null)PlaceBand();};
  WireSaverExit();saver.Show();if(band!=null&&band.IsVisible)band.Hide();Log("SAVER started");
 }
 static Color Hsv(double h){double c=1,x=1-Math.Abs(h/60%2-1);double r=0,g=0,b=0;if(h<60){r=c;g=x;}else if(h<120){r=x;g=c;}else if(h<180){g=c;b=x;}else if(h<240){g=x;b=c;}else if(h<300){r=x;b=c;}else{r=c;b=x;}return Color.FromRgb((byte)(r*255),(byte)(g*255),(byte)(b*255));}
 // Display Properties > Screen Saver, as a page in the XP folder window.
 void SaverPage(){
  string cur=SaverMode();double mins=10;try{var f=Here("Screensaver-Minutes.txt");if(File.Exists(f))mins=double.Parse(File.ReadAllText(f).Trim(),CultureInfo.InvariantCulture);}catch{}
  Group("Screen saver");var r=Row();
  foreach(var m in saverModes){var mode=m[0];Tile(r,(mode==cur?"● ":"")+m[1],mode=="slideshow"?6:mode=="none"?3:0,()=>{File.WriteAllText(Here("Screensaver.txt"),mode);Log("SAVER set "+mode);Refresh();},mode==cur?"Selected":m[2]);}
  Group("Preview");r=Row();
  foreach(var m in saverModes){var mode=m[0];if(mode=="none")continue;Tile(r,"Preview "+m[1],0,()=>{uint last;IdleSeconds(out last);var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};t.Tick+=(s,e)=>{t.Stop();uint l2;IdleSeconds(out l2);StartSaver(l2,mode);};t.Start();},"Move the mouse to stop");}
  Group("Wait");r=Row();
  foreach(var w in new[]{1,5,10,15,30,60}){int wm=w;Tile(r,(Math.Abs(mins-wm)<.01?"● ":"")+wm+(wm==1?" minute":" minutes"),13,()=>{File.WriteAllText(Here("Screensaver-Minutes.txt"),wm.ToString());Refresh();},Math.Abs(mins-wm)<.01?"Selected":"");}
  info.Text="Pick a screen saver. Windows' own lock and sleep settings are unchanged.";
 }
 void Tick(){var now=DateTime.Now;string label=now.ToString("h:mm tt",CultureInfo.GetCultureInfo("en-US"));if(time.Text!=label){time.Text=label;time.ToolTip=now.ToLongDateString();}timer.Interval=TimeSpan.FromSeconds(60-now.Second+.01);}
 void Fit(){
  if(desk.ActualWidth<150||desk.ActualHeight<100)return;
  if(first){normal=new Size(Math.Min(854,desk.ActualWidth-90),Math.Min(558,desk.ActualHeight-36));normalPos=new Point(Math.Max(88,(desk.ActualWidth-normal.Width)*.52),Math.Max(5,(desk.ActualHeight-normal.Height)*.44));first=false;}
  panel.Width=zoom?desk.ActualWidth:Math.Min(desk.ActualWidth,normal.Width);panel.Height=zoom?desk.ActualHeight:Math.Min(desk.ActualHeight,normal.Height);
  Canvas.SetLeft(panel,zoom?0:Math.Max(0,Math.Min(normalPos.X,desk.ActualWidth-panel.Width)));Canvas.SetTop(panel,zoom?0:Math.Max(0,Math.Min(normalPos.Y,desk.ActualHeight-panel.Height)));
 }
 void Zoom(){zoom=!zoom;Fit();}
 static FrameworkElement UpIcon(){
  var g=new Grid{Width=25,Height=24};g.Children.Add(ArtIcon(12,24));
  g.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M10,21 L10,12 L5,12 L13,3 L21,12 L16,12 L16,21 Z"),Fill=G("ADF06C","348E0E"),Stroke=B("356C13"),StrokeThickness=.85});return g;
 }
 static FrameworkElement Splitter(){
  var b=Box(null,B("ACA899"));b.BorderBrush=white;b.BorderThickness=new Thickness(0,0,1,0);b.Height=23;b.Width=2;b.Margin=new Thickness(3,0,3,0);return b;
 }
 void History(FrameworkElement anchor,int d){
  var cm=new ContextMenu{PlacementTarget=anchor,Placement=PlacementMode.Bottom};
  for(int i=pos+d;i>=0&&i<places.Count&&cm.Items.Count<12;i+=d){
   int slot=i;string label=places[i];cm.Items.Add(MI(label=="@help"?"Help and Support":label=="@control"?"Control Panel":label=="@plan"?"Makeover Plan":label.Replace("_","__"),()=>Travel(slot-pos),label==Home?0:12));
  }
  if(cm.Items.Count==0)cm.Items.Add(new MenuItem{Header="No history",IsEnabled=false});cm.IsOpen=true;
 }
 void Locations(FrameworkElement anchor){
  var cm=new ContextMenu{PlacementTarget=anchor,Placement=PlacementMode.Bottom,MinWidth=Math.Min(460,anchor.ActualWidth)};
  cm.Items.Add(MI(Home,()=>Nav(Home),0));cm.Items.Add(MI("Desktop",()=>Dir(desktop),0));cm.Items.Add(MI("My Documents",()=>Dir(docs),1));cm.Items.Add(MI("My Pictures",()=>Dir(pictures),6));cm.Items.Add(MI("My Music",()=>Dir(music),7));
  cm.Items.Add(MI("Local Disk (C:)",()=>Dir(@"C:\"),15));cm.IsOpen=true;
 }
 void Frame(){
  var frame=new DockPanel();panel=Box(frame,B("0054E3"));panel.BorderThickness=new Thickness(1);panel.BorderBrush=B("0831D9");panel.CornerRadius=new CornerRadius(8,8,0,0);panel.SnapsToDevicePixels=true;desk.Children.Add(panel);
  var cap=new DockPanel{Height=28,LastChildFill=true,Background=ArtBrush("Titlebar.png",glass)};
  AlignUI(panel);AlignUI(frame);RoundTop(cap,7);
  var buttons=Line();buttons.Margin=new Thickness(0,1,4,0);
  buttons.Children.Add(Glyph("–","Minimize",()=>panel.Visibility=Visibility.Collapsed,false,"Min"));
  buttons.Children.Add(Glyph("□","Maximize or restore",Zoom,false,"Max"));buttons.Children.Add(Glyph("×","Close pane",CloseView,true,"Close"));DockIt(cap,buttons,Dock.Right);
  var drag=new DockPanel{Background=clear};titleIcon=ArtIcon(0,18);titleIcon.Margin=new Thickness(5,1,5,0);DockIt(drag,titleIcon,Dock.Left);
  title=T(Home,13.33,white,true);title.FontFamily=new FontFamily(Trebuchet);title.Effect=Shadow(1,1,.7);drag.Children.Add(title);cap.Children.Add(drag);
  Point offset=new Point();drag.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount>1){Zoom();return;}offset=e.GetPosition(panel);drag.CaptureMouse();};drag.MouseMove+=(s,e)=>{if(!drag.IsMouseCaptured||zoom)return;Point m=e.GetPosition(desk);normalPos=new Point(m.X-offset.X,m.Y-offset.Y);Fit();};drag.MouseLeftButtonUp+=(s,e)=>drag.ReleaseMouseCapture();
  DockIt(frame,cap,Dock.Top);
  var interior=new DockPanel{Background=paper,Margin=new Thickness(2,0,2,2)};frame.Children.Add(interior);
  var mb=new Menu{Background=paper,FontSize=11,Height=23,FontFamily=new FontFamily(Tahoma),BorderBrush=B("D8D2BD"),BorderThickness=new Thickness(0,0,0,1)};
  Action<string,MenuItem[]> top=(label,items)=>{var m=MI(label);foreach(var i in items)m.Items.Add(i);mb.Items.Add(m);};
  Func<string,MenuItem> off=x=>{var d=MI(x);d.IsEnabled=false;return d;};Func<MenuItem> sep=()=>null;
  Action<string,MenuItem[]> topx=(label,items)=>{var m=MI(label);foreach(var i in items){if(i==null)m.Items.Add(new Separator());else m.Items.Add(i);}mb.Items.Add(m);};
  topx("_File",new[]{MI("_Open",OpenSelected),MI("_Explore",NativeExplorer,12),MI("Searc_h...",Search,10),sep(),off("Create _Shortcut"),off("_Delete"),off("Rena_me"),off("P_roperties"),sep(),MI("_Close",CloseView),MI("E_xit Windows XP",ConfirmExit)});
  topx("_Edit",new[]{off("_Undo"),sep(),off("Cu_t"),MI("_Copy address",()=>Clipboard.SetText(address.Text)),off("_Paste"),off("Paste _Shortcut"),sep(),MI("Select _All",()=>{address.Focus();address.SelectAll();}),off("_Invert Selection")});
  var goTo=MI("_Go To");goTo.Items.Add(MI("_Back\tAlt+Left Arrow",()=>Travel(-1)));goTo.Items.Add(MI("_Forward\tAlt+Right Arrow",()=>Travel(1)));goTo.Items.Add(MI("_Up One Level",Up));goTo.Items.Add(new Separator());goTo.Items.Add(MI("_My Computer",()=>Nav(Home),0));
  topx("_View",new[]{MI("_Explorer Bar",TogglePane),sep(),off("T_humbnails"),MI("Tile_s",()=>SetView(0)),MI("Ico_ns",()=>SetView(1)),MI("_List",()=>SetView(2)),off("_Details"),sep(),goTo,MI("_Refresh",Refresh)});
  topx("F_avorites",new[]{off("_Add to Favorites..."),off("_Organize Favorites..."),sep(),MI("My Computer",()=>Nav(Home),0),MI("My Documents",()=>Dir(docs),1),MI("My Pictures",()=>Dir(pictures),6),MI("My Music",()=>Dir(music),7),MI("Desktop",()=>Dir(desktop),0)});
  topx("_Tools",new[]{off("Map _Network Drive..."),off("_Disconnect Network Drive..."),off("_Synchronize..."),null,MI("_Control Panel",()=>Nav("@control"),8),MI("_Folder Options",()=>OpenExternal(Path.Combine(Environment.SystemDirectory,"control.exe"),"folders"),12),MI("_Makeover Plan",()=>Nav("@plan"),13)});
  topx("_Help",new[]{MI("_Help and Support Center",()=>Nav("@help"),11),null,MI("_About Windows XP",()=>Nav("@plan"),0)});
  var menurow=new DockPanel();
  var throbSrc=TryArtPng("Throbber.png");
  Border mark;
  if(throbSrc!=null){
   var throbIm=new Im{Source=throbSrc,Width=38,Height=22,Stretch=Stretch.Uniform};
   RenderOptions.SetBitmapScalingMode(throbIm,BitmapScalingMode.HighQuality);
   mark=Box(throbIm,white);mark.Width=38;mark.Height=22;
  }else{
   mark=Box(Flag(),white);mark.Width=38;mark.Height=22;mark.Padding=new Thickness(7,0,5,0);
  }
  DockIt(menurow,mark,Dock.Right);menurow.Children.Add(mb);
  DockIt(interior,menurow,Dock.Top);var rule=Rule();rule.Margin=new Thickness(0);DockIt(interior,rule,Dock.Top);
  var toolbar=Line();toolbar.Height=36;toolbar.Margin=new Thickness(4,0,0,0);
  Action<FrameworkElement,string,string,Action> tool=(im,label,tip,fn)=>{var row=Line();row.Children.Add(im);if(label!=""){var z=T(label,11,Brushes.Black);z.Margin=new Thickness(4,0,2,0);row.Children.Add(z);}toolbar.Children.Add(BarTool(row,tip,fn));};
  tool(ToolArt("Tool-Back",24,()=>Arrow("←","43AE2A",24)),"Back","Back (Alt+Left)",()=>Travel(-1));
  var backDrop=T("▾",10,Brushes.Black);toolbar.Children.Add(BarTool(backDrop,"Back history",()=>History(backDrop,-1)));
  tool(ToolArt("Tool-Forward",24,()=>Arrow("→","43AE2A",24)),"","Forward (Alt+Right)",()=>Travel(1));
  var fwdDrop=T("▾",10,Brushes.Black);toolbar.Children.Add(BarTool(fwdDrop,"Forward history",()=>History(fwdDrop,1)));
  tool(ToolArt("Tool-Up",24,UpIcon),"","Up one level",Up);toolbar.Children.Add(Splitter());
  tool(ToolArt("Tool-Search",24,()=>ArtIcon(10,24)),"Search","Search this folder",Search);tool(ToolArt("Tool-Folders",24,()=>ArtIcon(1,24)),"Folders","Toggle the folder pane",TogglePane);
  toolbar.Children.Add(Splitter());tool(ToolArt("Tool-Views",24,()=>ArtIcon(6,24)),"▾","Choose view",()=>{var cm=new ContextMenu{PlacementTarget=toolbar,Placement=PlacementMode.Bottom};cm.Items.Add(MI("Tiles",()=>SetView(0)));cm.Items.Add(MI("Icons",()=>SetView(1)));cm.Items.Add(MI("List",()=>SetView(2)));cm.IsOpen=true;});
  var tbBox=Box(toolbar,G("FAF9F5","ECE9D8"));tbBox.BorderBrush=B("D8D2BD");tbBox.BorderThickness=new Thickness(0,0,0,1);DockIt(interior,tbBox,Dock.Top);
  var ar=new DockPanel{Height=24,Margin=new Thickness(6,1,4,1)};var al=T("Address",11,B("444444"));al.Margin=new Thickness(0,0,6,0);DockIt(ar,al,Dock.Left);
  var go=Line();go.Children.Add(ToolArt("Go-Button",20,()=>Arrow("→","40A62F",17)));go.Children.Add(T(" Go",11,Brushes.Black));DockIt(ar,BarTool(go,"Go",Address),Dock.Right);
  address=new TextBox{FontFamily=new FontFamily(Tahoma),FontSize=11,VerticalContentAlignment=V.Center,Height=21,Background=white,Foreground=Brushes.Black,Padding=new Thickness(3,0,1,0)};
  address.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){Address();e.Handled=true;}};var addr=new DockPanel{Background=white};locationIcon=ArtIcon(0,16);locationIcon.Margin=new Thickness(3,0,2,0);DockIt(addr,locationIcon,Dock.Left);
  var down=T("▾",13,ink);down.HorizontalAlignment=H.Center;var drop=Box(down,G("E4EFFF","B6CDF8"));drop.Width=17;drop.Height=17;var dropArt=TryArtPng("Address-Drop.png");if(dropArt!=null){var dh=TryArtPng("Address-Drop-Hover.png")??dropArt;var di=new Im{Source=dropArt,Width=17,Height=20,Stretch=Stretch.Fill};drop.Child=di;drop.Background=null;drop.Height=20;drop.MouseEnter+=(s1,e1)=>di.Source=dh;drop.MouseLeave+=(s1,e1)=>di.Source=dropArt;}DockIt(addr,Cmd(drop,"Address locations",()=>Locations(addr)),Dock.Right);
  address.BorderThickness=new Thickness(0);address.Height=19;addr.Children.Add(address);
  var field=Box(addr,white);field.BorderBrush=B("7F9DB9");field.BorderThickness=new Thickness(1);field.Height=22;ar.Children.Add(field);DockIt(interior,ar,Dock.Top);
  info=T("Ready",11,Brushes.Black);info.Margin=new Thickness(6,1,0,1);info.VerticalAlignment=V.Center;var sline=new DockPanel();var grip=new Canvas{Width=12,Height=12,VerticalAlignment=V.Bottom,Margin=new Thickness(0,0,1,1)};for(int gr=0;gr<3;gr++)for(int gc=0;gc<=gr;gc++){double gx=9-3*gc,gy=9-3*(gr-gc);var lit=new System.Windows.Shapes.Rectangle{Width=2,Height=2,Fill=white};Canvas.SetLeft(lit,gx+1);Canvas.SetTop(lit,gy+1);grip.Children.Add(lit);var dot=new System.Windows.Shapes.Rectangle{Width=2,Height=2,Fill=B("ACA899")};Canvas.SetLeft(dot,gx);Canvas.SetTop(dot,gy);grip.Children.Add(dot);}DockIt(sline,grip,Dock.Right);sline.Children.Add(info);var status=Box(sline,paper);status.Height=20;status.BorderThickness=new Thickness(0,1,0,0);status.BorderBrush=B("D8D2BD");var bevel=new Border{Child=status,BorderBrush=white,BorderThickness=new Thickness(0,1,0,0)};DockIt(interior,bevel,Dock.Bottom);
  body=new DockPanel{Background=white};interior.Children.Add(body);pane=Box(null,G("7BA2E7","6375D6"),0);pane.Width=210;DockIt(body,pane,Dock.Left);
  view=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=white,Focusable=true};body.Children.Add(view);
  panel.IsVisibleChanged+=(s,e)=>UpdateTaskButton(task,panel.IsVisible);
  desk.SizeChanged+=(s,e)=>Fit();
 }
 void CloseView(){panel.Visibility=Visibility.Collapsed;taskKey.Visibility=Visibility.Collapsed;}
 void Refresh(){Nav(loc,false);}
 void SetView(int m){mode=m;Refresh();}
 void TogglePane(){folders=!folders;MakePane();}
 void Address(){if(address.Text.StartsWith("?")){Search();return;}var a=address.Text.Trim().Trim('"');if(a.StartsWith(@"\\")||a.StartsWith("//")){info.Text="Use My Network Places for remote folders.";return;}if(a.Equals(Home,StringComparison.OrdinalIgnoreCase))Nav(Home);else if(Directory.Exists(a))Nav(Path.GetFullPath(a));else if(a==title.Text)Refresh();else info.Text="Enter an existing folder path, or My Computer.";}
 void NativeExplorer(){if(Directory.Exists(loc))OpenExternal(loc);else if(loc==Home)Place("shell:MyComputerFolder");else OpenExternal(root);}
 void OpenSelected(){if(selected.Length>0)Pick(selected);else NativeExplorer();}
 void Travel(int delta){if(pos+delta>=0&&pos+delta<places.Count){pos+=delta;Nav(places[pos],false);}}
 void Up(){if(loc==Home)return;if(Directory.Exists(loc)){var up=Directory.GetParent(loc);if(up!=null){Nav(up.FullName);return;}}Nav(Home);}
 void Pick(string path){if(path==Home||path.StartsWith("@")||Directory.Exists(path))Nav(path);else if(File.Exists(path))OpenExternal(path);else info.Text="That item is no longer available.";}
 void Search(){
  if(!Directory.Exists(loc)){Place("shell:SearchHomeFolder");return;}
  string query=address.Text;
  if(!query.StartsWith("?")){address.Text="?";address.Focus();address.CaretIndex=1;info.Text="Type a name after ? and press Enter to filter this folder.";return;}
  Folder(loc,query.Substring(1));
 }

 void MakePane(){
  var a=new StackPanel{Margin=new Thickness(12,12,12,8)};int groups=0;pane.Child=new ScrollViewer{Content=a,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  Action<string,Border[]> section=(name,items)=>{
   var b=new StackPanel{Margin=new Thickness(0,0,0,12)};bool special=groups++==0;
   var hdr=new DockPanel();
   var chevUp=TryArtPng("Chevron-Up.png");var chevDown=TryArtPng("Chevron-Down.png");
   Im chevIm=null;System.Windows.Shapes.Path chevron=null;
   if(chevUp!=null&&chevDown!=null){
    chevIm=new Im{Source=chevUp,Width=19,Height=19,Stretch=Stretch.Uniform,Margin=new Thickness(1,0,2,0)};
    RenderOptions.SetBitmapScalingMode(chevIm,BitmapScalingMode.HighQuality);
    DockIt(hdr,chevIm,Dock.Right);
   }else{
    chevron=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,3 L4,0 L8,3 M0,7 L4,4 L8,7"),Stroke=special?white:B("215DC6"),StrokeThickness=1.4,VerticalAlignment=V.Center,HorizontalAlignment=H.Center,RenderTransformOrigin=new Point(.5,.5)};
    var circle=Box(chevron,special?B("2553C2"):white);circle.BorderBrush=special?B("8FB0EC"):B("B2C5EC");circle.BorderThickness=new Thickness(1);circle.CornerRadius=new CornerRadius(9);circle.Width=17;circle.Height=17;circle.Margin=new Thickness(1,0,2,0);DockIt(hdr,circle,Dock.Right);
   }
   hdr.Children.Add(T(name,11.2,special?white:B("215DC6"),true));
   var head=Box(hdr,special?Horiz("0C4ECD:0","2665DA:0.6","3A7CE6:1"):Horiz("FFFFFF:0","C6D3F7:1"));
   if(TryArtPng("Taskpane-Header.png")==null&&TryArtPng("Taskpane-Header-Slice.png")!=null)head.Background=ArtBrush("Taskpane-Header-Slice.png",G("FFFFFF","E2EBFC"));
   head.Padding=new Thickness(10,5,5,5);head.CornerRadius=new CornerRadius(4,4,0,0);
   var cols=new StackPanel{Margin=new Thickness(5,5,4,5)};foreach(var i in items)cols.Children.Add(i);
   var abc=Box(cols,special?B("EFF3FF"):B("D6DFF7"));abc.BorderBrush=white;abc.BorderThickness=new Thickness(1,0,1,1);
   head.Cursor=Cursors.Hand;b.Children.Add(Cmd(head,"Toggle "+name,()=>{bool open=abc.Visibility!=Visibility.Visible;abc.Visibility=open?Visibility.Visible:Visibility.Collapsed;if(chevIm!=null)chevIm.Source=open?chevUp:chevDown;else if(chevron!=null)chevron.RenderTransform=new RotateTransform(open?0:180);}));b.Children.Add(abc);a.Children.Add(b);
  };
  Func<string,int,Action,Border> ln=(s,i,go)=>{var k=Link(s,i,go,false,16,B("215DC6"));k.Cursor=Cursors.Hand;return k;};
  if(folders){
   var items=new List<Border>{ln("Desktop",0,()=>Dir(desktop)),ln(Home,0,()=>Nav(Home)),ln("My Documents",1,()=>Dir(docs)),ln("My Pictures",6,()=>Dir(pictures)),ln("My Music",7,()=>Dir(music))};
   foreach(var d in DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed)){string v=d.Name;items.Add(ln(v,15,()=>Dir(v)));}
   section("Folders",items.ToArray());
  }else if(loc==Home){
   section("System Tasks",new[]{ln("View system information",0,()=>Q("ms-settings:about")),ln("Add or remove programs",1,()=>Q("ms-settings:appsfeatures")),ln("Change a setting",8,()=>Nav("@control"))});
  }else{
   section("File and Folder Tasks",new[]{ln("Up one level",12,Up),ln("Open in File Explorer",1,NativeExplorer),ln("Refresh this view",0,Refresh)});
  }
  section("Other Places",new[]{ln("My Network Places",2,()=>Place("shell:NetworkPlacesFolder")),ln("My Documents",1,()=>Dir(docs)),ln(Home,0,()=>Nav(Home)),ln("Control Panel",8,()=>Nav("@control"))});
  var details=T(title.Text,11,ink,true);details.TextWrapping=TextWrapping.Wrap;section("Details",new[]{Box(details,clear,4),ln("Windows XP help",11,()=>Nav("@help"))});
 }
 void Group(string name){
  var t=T(name,12,B("003399"),true);t.Margin=new Thickness(0,8,0,4);strip.Children.Add(t);var b=Box(null,Horiz("7BA2E7:0","C4D9FA:0.65","FFFFFF:1"));b.Height=1;b.Margin=new Thickness(0,0,0,6);strip.Children.Add(b);
 }
 WrapPanel Row(){var a=new WrapPanel{Margin=new Thickness(2,0,0,8)};strip.Children.Add(a);return a;}
 void Tile(Panel row,string label,int idx,Action go,string note="",string path=null,bool directory=false){
  var p=new StackPanel{Orientation=mode==1?R.Vertical:R.Horizontal,VerticalAlignment=V.Center};var im=ArtIcon(idx,mode==2?16:mode==1?32:48);im.Margin=new Thickness(3,0,6,0);p.Children.Add(im);
  var content=new StackPanel{VerticalAlignment=V.Center,MaxWidth=mode==1?90:mode==2?345:128};var txt=T(label,11,Brushes.Black);txt.TextAlignment=mode==1?TextAlignment.Center:TextAlignment.Left;content.Children.Add(txt);if(!String.IsNullOrEmpty(note)&&mode==0)content.Children.Add(T(note,10.5,B("666666")));p.Children.Add(content);
  var b=Box(p,clear,2);b.Width=mode==1?99:mode==2?390:185;b.Height=mode==2?26:mode==1?66:56;b.Margin=new Thickness(0,1,0,2);b.ToolTip=label;b.Focusable=true;
  b.MouseEnter+=(s,e)=>{if(!b.IsKeyboardFocused)b.Background=B("EAF4FF");};b.MouseLeave+=(s,e)=>{if(!b.IsKeyboardFocused)b.Background=clear;};
  b.GotKeyboardFocus+=(s,e)=>{selected=path??"";b.Background=B("CDE3FB");info.Text=label;};b.LostKeyboardFocus+=(s,e)=>b.Background=clear;
  b.MouseLeftButtonDown+=(s,e)=>{b.Focus();if(e.ClickCount==2)go();e.Handled=true;};b.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){go();e.Handled=true;}};
  Action menu=()=>{var cm=new ContextMenu{PlacementTarget=b,Placement=PlacementMode.Bottom};
   cm.Items.Add(MI("_Open",go,idx));if(directory&&path!=null)cm.Items.Add(MI("Explore in Windows",()=>OpenExternal(path),12));
   cm.IsOpen=true;};
  b.MouseRightButtonUp+=(s,e)=>{e.Handled=true;b.Focus();menu();};
  b.KeyDown+=(s,e)=>{if(e.Key==Key.Apps||(e.Key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift)){e.Handled=true;menu();}};
  System.Windows.Automation.AutomationProperties.SetName(b,label);row.Children.Add(b);
 }
 // XP Category View Control Panel; each item opens the matching Windows setting.
 // A toolbar image from Art\ (with -Hover), or the code-drawn fallback.
 static FrameworkElement ToolArt(string name,int size,Func<FrameworkElement> fallback){
  var a=SizedArt(name,size);if(a==null)return fallback();var h=SizedArt(name+"-Hover",size)??a;
  var im=new Im{Source=a,Width=size,Height=size,VerticalAlignment=V.Center};im.MouseEnter+=(s,e)=>im.Source=h;im.MouseLeave+=(s,e)=>im.Source=a;return im;
 }
 // Original desktop helper (a little XP-style computer), bottom-right of the desktop. Click for a tip; right-click to hide.
 void MakeHelper(){
  if(File.Exists(Here("Helper-Off.txt")))return;
  var idle=TryArtPng("Helper-Idle.png");if(idle==null)return;
  var wave=TryArtPng("Helper-Wave.png")??idle;var think=TryArtPng("Helper-Think.png")??idle;var point=TryArtPng("Helper-Point.png")??idle;var bubbleArt=TryArtPng("Helper-Bubble.png");
  string[] tips={"Hi! Click Start, or press Ctrl+Space, to open the Start menu.","Screen savers live in Control Panel > Screen Saver.","Classic games are in All Programs > Games.","Turn Off Computer has Stand By, Turn Off and Restart.","Click the signal bars in the tray to see your Wi-Fi.","Double-click My Computer to browse your drives.","Right-click me and choose Hide to put me away."};
  int tipAt=0;
  var host=new Grid{HorizontalAlignment=H.Right,VerticalAlignment=V.Bottom,Margin=new Thickness(0,0,24,14)};
  var col=new StackPanel();
  var bubble=new Grid{Width=220,Height=90,Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,40,0),HorizontalAlignment=H.Right};
  if(bubbleArt!=null)bubble.Children.Add(new Im{Source=bubbleArt,Width=220,Height=90});else bubble.Children.Add(new Border{Background=B("FFFFE1"),BorderBrush=Brushes.Black,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7)});
  var say=T("",11,Brushes.Black);say.TextWrapping=TextWrapping.Wrap;say.Margin=new Thickness(12,10,14,24);bubble.Children.Add(say);
  var face=new Im{Source=idle,Width=96,Height=96,HorizontalAlignment=H.Right,Cursor=Cursors.Hand,ToolTip="Windows XP helper"};
  col.Children.Add(bubble);col.Children.Add(face);host.Children.Add(col);
  var hide=new DispatcherTimer{Interval=TimeSpan.FromSeconds(9)};hide.Tick+=(s,e)=>{hide.Stop();bubble.Visibility=Visibility.Collapsed;face.Source=idle;};
  Action<string,BitmapSource> talk=(text,pose)=>{say.Text=text;face.Source=pose;bubble.Visibility=Visibility.Visible;hide.Stop();hide.Start();};
  face.MouseLeftButtonUp+=(s,e)=>{talk(tips[tipAt%tips.Length],tipAt%3==0?point:tipAt%3==1?think:wave);tipAt++;e.Handled=true;};
  var cm=new ContextMenu();cm.Items.Add(MI("_Next tip",()=>{talk(tips[tipAt%tips.Length],point);tipAt++;}));cm.Items.Add(MI("_Hide",()=>{try{File.WriteAllText(Here("Helper-Off.txt"),"hidden");}catch{}stage.Children.Remove(host);Log("HELPER hidden");}));face.ContextMenu=cm;
  stage.Children.Insert(stage.Children.IndexOf(desk)+1,host);
  var hello=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};hello.Tick+=(s,e)=>{hello.Stop();talk(tips[0],wave);tipAt=1;};hello.Start();
 }
 void ControlPanel(){
  Group("Pick a category");var r=Row();
  Action<string,int,string,string> cat=(label,icon,note,uri)=>Tile(r,label,icon,()=>{if(uri.StartsWith("control:"))OpenExternal(Path.Combine(Environment.SystemDirectory,"control.exe"),uri.Substring(8));else Q(uri);},note);
  cat("Appearance and Themes",14,"Wallpaper, colors, screen saver","ms-settings:personalization");
  cat("Network and Internet Connections",2,"Wi-Fi, Ethernet, VPN","ms-settings:network");
  cat("Add or Remove Programs",1,"Installed apps","ms-settings:appsfeatures");
  cat("Sounds, Speech, and Audio Devices",7,"Volume, speakers, microphone","ms-settings:sound");
  cat("Performance and Maintenance",15,"Storage, power, system info","ms-settings:storagesense");
  cat("Printers and Other Hardware",9,"Printers, mouse, keyboard","ms-settings:devices");
  cat("User Accounts",0,"Your account, sign-in options","ms-settings:yourinfo");
  cat("Date, Time, Language, and Regional Options",13,"Clock, language, region","ms-settings:dateandtime");
  cat("Accessibility Options",10,"Narrator, magnifier, text size","ms-settings:easeofaccess");
  cat("Security Center",8,"Virus protection, firewall","windowsdefender:");
  Group("See also");r=Row();
  Tile(r,"Screen Saver",0,()=>Nav("@saver"),"Windows XP screen savers");
  cat("Display",0,"Resolution, scale, night light","ms-settings:display");
  cat("Mouse",8,"Touchpad and pointer","ms-settings:mousetouchpad");
  cat("Power Options",8,"Sleep, battery","ms-settings:powersleep");
  cat("System",0,"About this computer","ms-settings:about");
  cat("Windows Update",8,"Updates","ms-settings:windowsupdate");
  cat("Folder Options",12,"File Explorer options","control:folders");
  cat("Fonts",13,"Installed fonts","ms-settings:fonts");
  cat("Bluetooth and Other Devices",9,"Pair devices","ms-settings:bluetooth");
  cat("Windows Control Panel",8,"The full Windows Control Panel","control:");
  info.Text="Pick a category. Each one opens the matching Windows setting.";
 }
 void Computer(){
  Group("Files Stored on This Computer");var r=Row();
  var shared=Special(F.CommonDocuments);if(Directory.Exists(shared))Tile(r,"Shared Documents",1,()=>Dir(shared),"Shared files",shared,true);
  Tile(r,UserName()+"'s Documents",1,()=>Dir(docs),"Personal documents",docs,true);
  Group("Hard Disk Drives");var drives=Row();
  foreach(var d in DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed)){
   string name=d.Name;string extra="Local disk";try{extra=String.Format("{0:0.#} GB free of {1:0.#} GB",d.AvailableFreeSpace/1073741824d,d.TotalSize/1073741824d);}catch(IOException){}catch(UnauthorizedAccessException){}
   Tile(drives,"Local Disk ("+name.Substring(0,2)+")",15,()=>Dir(name),extra,name,true);
  }
  var optical=DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.CDRom).ToArray();
  if(optical.Length>0){Group("Devices with Removable Storage");var other=Row();foreach(var d in optical){string target=d.Name;Tile(other,"CD Drive ("+target.TrimEnd('\\')+")",15,()=>OpenExternal(target),"Optical drive",target,true);}}
  info.Text="Double-click an item to open it.";
 }
 class Item{public string path;public bool dir;}
 async void Folder(string folder,string query=""){
  await LoadFolder(folder,query);
 }
 async Task LoadFolder(string folder,string query){
  int request=++revision;info.Text="Reading folder…";view.Cursor=Cursors.Wait;string problem="";
  var list=await Task.Run(()=>{
   var a=new List<Item>();
   try{
    DirectoryInfo source=new DirectoryInfo(folder);
    foreach(var entry in source.EnumerateFileSystemInfos()){
     if(System.Threading.Volatile.Read(ref revision)!=request)return new List<Item>();
     if(query!=""&&entry.Name.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)<0)continue;
     var atr=entry.Attributes;if((atr&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
     a.Add(new Item{path=entry.FullName,dir=(atr&FileAttributes.Directory)!=0});
    }
    a.Sort((x,y)=>x.dir!=y.dir?y.dir.CompareTo(x.dir):StringComparer.CurrentCultureIgnoreCase.Compare(x.path,y.path));
   }catch(Exception err){problem=err.Message;}return a;
  });
  if(revision!=request||loc!=folder)return;
  selected="";strip.Children.Clear();view.ScrollToTop();
  var row=Row();int count=0;
  foreach(var item in list.Take(200)){
   if(revision!=request)return;
   string p=item.path;string ext=Path.GetExtension(p).ToLowerInvariant();int idx=item.dir?12:ext==".jpg"||ext==".png"||ext==".bmp"?6:ext==".mp3"||ext==".wav"?7:13;
   Tile(row,Path.GetFileName(p),idx,()=>Pick(p),item.dir?"File Folder":ext.TrimStart('.').ToUpperInvariant()+" File",p,item.dir);
   if(++count%20==0)await Dispatcher.Yield(DispatcherPriority.Background);
  }
  if(revision!=request)return;
  view.ClearValue(CursorProperty);
  if(list.Count==0||problem!="")TextLine(problem==""?"No items to display.":problem);
  if(list.Count>200)strip.Children.Add(Link("Open the full folder in File Explorer",12,NativeExplorer,false,20,ink));
  info.Text=list.Count>200?"First 200 of "+list.Count+" sorted items. Use File Explorer for the full list.":list.Count+" item(s)";
 }
 void TextLine(string s){var t=T(s,12,Brushes.Black);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=18;t.Margin=new Thickness(0,2,0,6);strip.Children.Add(t);}
 void Notes(bool plan){
  Group(plan?"Windows XP   •   Display 1":"Using Windows XP");
#if GITHUB_BUILD
  TextLine(Credit);
#endif
  if(plan){
   TextLine("Original artwork and a Luna Blue desktop for the 1920 × 1080 laptop display. Your desktop scale stays at 125%.");
   Group("What changes here");
   TextLine("The XP Start menu, Quick Launch, My Computer, folder navigation, buttons and scrollbars run inside this window. The laptop wallpaper is also set in Windows.");
   TextLine("Your other apps keep their own menus and window frames. Click the tray chevron to return to Windows and its security icons. No theme patcher, service or Windows security change is required.");
   Group("Project files");
   foreach(var f in new[]{"PLAN.md","RESEARCH.md","ARTWORK.md","CHANGELOG.md","REVERT.md"}){var path=Here(f);if(File.Exists(path))strip.Children.Add(Link(f,13,()=>OpenExternal(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+path+"\""),false,19,ink));}
   strip.Children.Add(Link("Open the project folder",12,()=>Dir(root),true,21,ink));
  }else{
   TextLine("Double-click a desktop icon or folder tile. The green start button opens the two-column menu. All Programs lists local Start menu shortcuts and includes a link to the Windows list.");
   Group("Keyboard");
   TextLine("Ctrl+Space opens Start inside the app. F6 moves focus to the XP bar and back. Alt+Left and Alt+Right go back and forward. Alt+Up goes up a folder. Ctrl+L selects the address. F5 refreshes the current view. Type ? and part of a name in the address bar to filter a folder.");
   Group("Your Windows desktop");
   TextLine("Click ‹ near the clock to minimize Windows XP. Alt+F4 or Start > Exit Windows XP closes this app. Your real taskbar, programs and desktop remain available.");
   TextLine("This file browser is for navigation. Hidden and system files are omitted and file extensions are visible here. Use Windows Explorer for edits, removable drives, file properties and large folders.");
   TextLine("Windows controls external programs and dialogs. They may open on their previous screen. Windows XP is designed for the laptop panel and does not move other windows.");
   Group("Appearance");TextLine("The menu, toolbar, title bars and controls use local XP-style resources. Sign-in, boot and system sounds remain Windows defaults.");
  }
  info.Text="Windows XP     |     Local desktop companion";
 }
 void Nav(string path,bool remember=true){
  HideStart();if(IsLoaded&&!testing)Front();revision++;view.ClearValue(CursorProperty);selected="";
  if(remember&&(pos<0||path!=loc)){if(pos+1<places.Count)places.RemoveRange(pos+1,places.Count-pos-1);places.Add(path);pos=places.Count-1;}
  loc=path;panel.Visibility=Visibility.Visible;taskKey.Visibility=Visibility.Visible;
  string caption=path==Home?Home:path=="@control"?"Control Panel":path=="@saver"?"Screen Saver":path=="@plan"?"Makeover Plan":path=="@help"?"Help and Support":Path.GetFileName(path.TrimEnd('\\'));
  if(String.IsNullOrEmpty(caption))caption=path;
  int n=path==Home?0:path=="@control"?8:path=="@saver"?0:path=="@plan"?13:path=="@help"?11:path==docs?1:path==music?7:path==pictures?6:12;
  locationIcon.Source=titleIcon.Source=taskIcon.Source=icons[n];title.Text=taskText.Text=caption;address.Text=path.StartsWith("@")?caption:path;
  MakePane();strip=new StackPanel{Margin=new Thickness(13,7,12,9)};view.Content=strip;view.ScrollToTop();
  if(path==Home)Computer();else if(path=="@control")ControlPanel();else if(path=="@saver")SaverPage();else if(path.StartsWith("@"))Notes(path=="@plan");else Folder(path);
 }
 void Keys(object s,KeyEventArgs e){
  var k=e.Key==Key.System?e.SystemKey:e.Key;
  if(k==Key.F6&&band!=null&&band.IsVisible){HideStart();band.Activate();startKey.Focus();e.Handled=true;return;}
  if(k==Key.Escape&&Keyboard.Modifiers==ModifierKeys.None){if(start.IsVisible){CloseStart(true);e.Handled=true;}return;}
  if(Keyboard.Modifiers==ModifierKeys.Control&&k==Key.Space)ToggleStart();
  else if(start.IsVisible&&(k==Key.Up||k==Key.Down||k==Key.Left||k==Key.Right)){var focus=Keyboard.FocusedElement as UIElement;if(focus!=null)focus.MoveFocus(new TraversalRequest(k==Key.Up?FocusNavigationDirection.Up:k==Key.Down?FocusNavigationDirection.Down:k==Key.Left?FocusNavigationDirection.Left:FocusNavigationDirection.Right));}
  else if(Keyboard.Modifiers==ModifierKeys.Control&&k==Key.L){if(!panel.IsVisible)Nav(Home);address.Focus();address.SelectAll();}
  else if(Keyboard.Modifiers==ModifierKeys.Alt&&k==Key.Left)Travel(-1);
  else if(Keyboard.Modifiers==ModifierKeys.Alt&&k==Key.Right)Travel(1);
  else if(Keyboard.Modifiers==ModifierKeys.Alt&&k==Key.Up)Up();
  else if(k==Key.F5)Refresh();else if(Keyboard.Modifiers==ModifierKeys.Control&&k==Key.W)CloseView();
  else return;e.Handled=true;
 }

 static PanelInfo LaptopScreen(){return NativeBars.LaptopScreen();}
 static string Sig(PanelInfo p){return p==null?"":p.Bounds+"|"+p.WorkingArea+"|"+p.Dpi;}
 // Close every open context menu and tooltip (separate popup windows) and the exit prompt.
 static readonly List<ContextMenu> openMenus=new List<ContextMenu>();static readonly List<System.Windows.Controls.ToolTip> openTips=new List<System.Windows.Controls.ToolTip>();
 static void TrackPopups(){
  EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,new RoutedEventHandler((s,e)=>{var m=s as ContextMenu;if(m!=null&&!openMenus.Contains(m))openMenus.Add(m);}));
  EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.ClosedEvent,new RoutedEventHandler((s,e)=>openMenus.Remove(s as ContextMenu)));
  EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ToolTip),System.Windows.Controls.ToolTip.OpenedEvent,new RoutedEventHandler((s,e)=>{var t=s as System.Windows.Controls.ToolTip;if(t!=null&&!openTips.Contains(t))openTips.Add(t);}));
  EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ToolTip),System.Windows.Controls.ToolTip.ClosedEvent,new RoutedEventHandler((s,e)=>openTips.Remove(s as System.Windows.Controls.ToolTip)));
 }
 void CloseAllPopups(){if(balloon!=null)balloon.IsOpen=false;foreach(var m in openMenus.ToArray())m.IsOpen=false;foreach(var t in openTips.ToArray())t.IsOpen=false;CancelExit();}
 static bool Laptop(){return LaptopScreen()!=null;}

 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr w,out Side r);
 static DateTime processStart=Process.GetCurrentProcess().StartTime;
 static bool testing;
 internal static void Log(string note){
  try{File.AppendAllText(Here(testing?"Test-log.txt":"WindowsXP.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+"  "+note+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 static bool AwaitPanel(){
  if(Laptop())return true;
  using(var changed=new System.Threading.AutoResetEvent(false)){
   EventHandler signal=(s,e)=>{try{changed.Set();}catch(ObjectDisposedException){}};
   Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=signal;
   try{
    var clock=Stopwatch.StartNew();
    while(!Laptop()){
     int remaining=9000-(int)clock.ElapsedMilliseconds;
     if(remaining<=0||!changed.WaitOne(remaining))return Laptop();
    }return true;
   }finally{Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=signal;}
  }
 }
 readonly DispatcherTimer settle=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
 bool sizing,paused,closing,fitQueued,contentSeen,wasMinimized;
 void SuspendPanel(){
  if(closing)return;
  if(!paused){
   wasMinimized=WindowState==WindowState.Minimized;hadFocus=IsActive||(band!=null&&band.IsActive)||(startWin!=null&&startWin.IsActive);paused=true;confirmed=false;
   watch.Stop();Cover(Hwnd(this),true);Cover(Hwnd(band),true);if(band!=null&&band.IsVisible)band.Hide();
   RestoreNativeBar();
   HideStart();CloseAllPopups();
   timer.Stop();Log("HIDE internal panel not available or layout changing");
   if(IsVisible)Hide();
  }
  confirmed=false;settle.Stop();settle.Interval=TimeSpan.FromSeconds(2);settle.Start();
 }
 void ResumePanel(){
  settle.Stop();if(closing||!paused)return;
  if(!Laptop()){confirmed=false;Log("WAIT internal panel absent after settling");return;}
  if(!confirmed){confirmed=true;Log("RECOVERY first panel check passed");settle.Interval=TimeSpan.FromMilliseconds(300);settle.Start();return;}
  Log("RECOVERY second panel check passed");
  paused=false;ShowActivated=false;ResizeDesk();
  if(paused)return;
  if(wasMinimized)WindowState=WindowState.Minimized;
  Show();ResizeDesk();Cover(Hwnd(this),false);RequestFit();Tick();timer.Start();watch.Start();CheckBar();SyncNativeBar();panelSig=Sig(LaptopScreen());Log("RESUME on CMN15F5");
  // Give focus back only if Windows XP had it and nothing else has taken it since.
  if(hadFocus){hadFocus=false;var f=GetForegroundWindow();string c=f==IntPtr.Zero?"":NativeBars.ClassOf(f);if(f==IntPtr.Zero||c=="Progman"||c=="WorkerW"||c=="Shell_TrayWnd")Activate();}
 }
 void ResizeDesk(){
  if(sizing||closing)return;
  if(paused)return;
  sizing=true;
  try{
   var target=LaptopScreen();if(target==null){SuspendPanel();return;}
   panelSig=Sig(target);
   if(WindowState==WindowState.Minimized)return;
   var a=target.WorkingArea;
   var hwnd=new System.Windows.Interop.WindowInteropHelper(this).Handle;
   if(hwnd==IntPtr.Zero){Left=a.Left;Top=a.Top;Width=800;Height=540;return;}
   Side r;if(!GetWindowRect(hwnd,out r)||r.left!=a.Left||r.top!=a.Top||r.right!=a.Right||r.bottom!=a.Bottom){
    if(!SetWindowPos(hwnd,IntPtr.Zero,a.Left,a.Top,a.Width,a.Height,0x14))SuspendPanel();
   }if(band!=null&&band.IsVisible)PlaceBand();
  }finally{sizing=false;}
 }
 void RequestFit(){
  if(Dispatcher.HasShutdownStarted||fitQueued||closing||paused)return;fitQueued=true;
  Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(()=>{fitQueued=false;ResizeDesk();}));
 }
 void DisplayChanged(object sender,EventArgs e){
  if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(()=>{
   if(closing)return;
   // A TV power or input change also raises this event. Only suspend when the laptop panel itself is gone or has changed.
   var now=LaptopScreen();
   if(!paused&&now!=null&&panelSig!=""&&Sig(now)==panelSig){Log("DISPLAY change ignored; laptop panel unchanged");RequestFit();return;}
   SuspendPanel();
  }));
 }
 void AreaChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e){if(e.PropertyName=="WorkArea")RequestFit();}
 Ridge(bool test,bool reviewing,bool logon){
  Title=appTitle;Icon=GetArt(0,48);settle.Tick+=(s,e)=>ResumePanel();FontFamily=new FontFamily(Tahoma);FontSize=11;Foreground=Brushes.Black;
  WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;ShowActivated=!logon;
  AlignUI(this);
  if(!test)ResizeDesk();else{Width=1536;Height=816;}
  SetUpDesk();PreviewKeyDown+=Keys;
  if(!test){
   // Switch in the state-change event, without waiting for the 900 ms health check.
   StateChanged+=(s,e)=>{if(IsLoaded&&!paused&&!closing){CheckBar();SyncNativeBar();}};
   Activated+=(s,e)=>Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(ExternalTasks));ContentRendered+=(s,e)=>{CloseSplash();if(previewSaver!=null){var pm=previewSaver;previewSaver=null;var pt=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};pt.Tick+=(s9,e9)=>{pt.Stop();uint l9;IdleSeconds(out l9);StartSaver(l9,pm);};pt.Start();}ExternalTasks();if(!contentSeen){contentSeen=true;Log("FIRST WINDOW "+(logon?"sign-in":"desktop")+" "+Math.Round((DateTime.Now-processStart).TotalMilliseconds)+" ms, tier "+(RenderCapability.Tier>>16));}};
   SourceInitialized+=(s,e)=>{Guard(this);ResizeDesk();};Loaded+=(s,e)=>{RequestFit();watch.Start();CheckBar();Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>{first=true;Fit();}));};LocationChanged+=(s,e)=>{if(IsLoaded&&!sizing)RequestFit();};StateChanged+=(s,e)=>RequestFit();DpiChanged+=(s,e)=>RequestFit();Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;SystemParameters.StaticPropertyChanged+=AreaChanged;}
  Closed+=(s,e)=>{closing=true;RestoreNativeBar();if(saver!=null)saver.Close();Dispatcher.BeginInvoke(new Action(()=>{if(Application.Current!=null)Application.Current.Shutdown();}));watch.Stop();if(wifiTimer!=null)wifiTimer.Stop();if(startWin!=null)startWin.Close();if(band!=null)band.Close();settle.Stop();timer.Stop();Log("EXIT window closed");Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;SystemParameters.StaticPropertyChanged-=AreaChanged;};
  if(logon){panel.Visibility=Visibility.Collapsed;taskKey.Visibility=Visibility.Collapsed;}else Nav(reviewing?"@plan":Home);
 }
 void Render(string path,int width=1536,int height=816,int dpi=96){
  PaintDesktop(dpi,binFull);
  Visual visual=(Visual)Content;
  while(VisualTreeHelper.GetParent(visual) is Visual)visual=(Visual)VisualTreeHelper.GetParent(visual);
  VisualTreeHelper.SetRootDpi(visual,new DpiScale(dpi/96.0,dpi/96.0));
  var c=(FrameworkElement)Content;first=true;c.Measure(new Size(width,height));c.Arrange(new Rect(0,0,width,height));c.UpdateLayout();Fit();c.UpdateLayout();
  var bmp=new RenderTargetBitmap(width*dpi/96,height*dpi/96,dpi,dpi,PixelFormats.Pbgra32);bmp.Render(c);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(Here(path)))enc.Save(f);
 }
 async Task Bench(){
  string folder=Here("TestFiles-"+Guid.NewGuid().ToString("N"));
  if(Directory.Exists(folder))throw new IOException("Fixture already present");
  Directory.CreateDirectory(folder);string group=Path.Combine(folder,"ZZZ folder");var created=new List<string>();
  try{
   for(int i=5005;i>0;i--){
    string path=Path.Combine(folder,"Sample-"+i.ToString("D5")+".txt");
    using(File.Open(path,FileMode.CreateNew,FileAccess.Write))created.Add(path);
   }
   Directory.CreateDirectory(group);
   var c=(FrameworkElement)Content;
   Action layout=()=>{c.Measure(new Size(1536,864));c.Arrange(new Rect(0,0,1536,864));c.UpdateLayout();};
   layout();loc=folder;strip.Children.Clear();
   int beats=0;long delay=0,last=0;var clock=Stopwatch.StartNew();
   var beat=new DispatcherTimer(DispatcherPriority.Input,Dispatcher){Interval=TimeSpan.FromMilliseconds(12)};
   beat.Tick+=(s,e)=>{long ms=clock.ElapsedMilliseconds;delay=Math.Max(delay,ms-last);last=ms;beats++;};beat.Start();
   await LoadFolder(folder,"");long scanned=clock.ElapsedMilliseconds;layout();long measured=clock.ElapsedMilliseconds;
   var drawing=new RenderTargetBitmap(1920,1080,120,120,PixelFormats.Pbgra32);drawing.Render(c);
   long total=clock.ElapsedMilliseconds;beat.Stop();
   var row=(WrapPanel)strip.Children[0];
   if(row.Children.Count!=200||(string)((FrameworkElement)row.Children[0]).ToolTip!="ZZZ folder"||(string)((FrameworkElement)row.Children[199]).ToolTip!="Sample-00199.txt")throw new Exception("Sort or visibility check failed");
   if(row.Children.OfType<FrameworkElement>().Any(x=>x.ContextMenu!=null))throw new Exception("Eager context menu");
   await LoadFolder(folder,"Sample-05005");if(((WrapPanel)strip.Children[0]).Children.Count!=1)throw new Exception("Filter failed");
   File.WriteAllText(Here("Benchmark.txt"),"5005 files + 1 folder. Verified sorted first 200, directories first, lazy menus and full-set name filter."+Environment.NewLine+
     "Background enumeration, sorting and tile construction "+scanned+" ms. Layout complete at "+measured+" ms. First offscreen 1920 x 1080 render at "+total+" ms."+Environment.NewLine+
     "Input-priority timer ticks during load: "+beats+". Largest observed gap before final offscreen draw: "+Math.Max(delay,measured-last)+" ms. This is a local test, not a guarantee for network folders or all system loads.");
  }finally{
   foreach(string f in created)File.Delete(f);
   if(Directory.Exists(group))Directory.Delete(group,false);
   Directory.Delete(folder,false);
  }
 }
 void RunBench(){
  var frame=new DispatcherFrame();Task work=null;
  Dispatcher.BeginInvoke(new Action(()=>{work=Bench();work.ContinueWith(t=>Dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)));}));
  Dispatcher.PushFrame(frame);work.GetAwaiter().GetResult();
 }
 void Compare(){
  var surface=new Canvas{Height=305,Width=1360,Background=B("EFF4FB")};
  Action<UIElement,int,int> add=(v,x,y)=>{surface.Children.Add(v);Canvas.SetLeft(v,x);Canvas.SetTop(v,y);};
  add(T("Laptop taskbar choices",21,ink,true),20,12);add(T("Illustration   •   Display 1",12,B("536B95")),1190,20);
  var grass=WallBrush(new Rect(0,.69,1,.31));grass.Freeze();
  for(int i=0;i<2;i++){
   int x=20+670*i;var part=new Grid{Width=650,Height=191,Background=grass};
   add(T(i==0?"Before   ·   two bars":"Selected   ·   XP bar only",16,i==0?ink:B("156332"),true),x,57);add(part,x,88);
   var column=new StackPanel{VerticalAlignment=V.Bottom};part.Children.Add(column);
   var row=new DockPanel{Height=i==0?31:42,Background=ArtBrush("Taskbar-Background.png",taskblue)};
   var cmpSb=TryArtPng("Start-Button.png");
   Border b;
   if(cmpSb!=null){var sbB=new ImageBrush(cmpSb){Stretch=Stretch.Fill};sbB.Freeze();b=Box(null,sbB);b.Width=97;}
   else{var f=Line();f.Children.Add(Flag());var s=T("start",19,white,true);s.FontFamily=new FontFamily("Franklin Gothic Medium");s.FontStyle=FontStyles.Italic;s.Effect=Shadow(1,1,.8);f.Children.Add(s);b=Box(f,G("7DB67F","399538","218224"));b.CornerRadius=new CornerRadius(0,10,10,0);b.Padding=new Thickness(9,0,13,0);}
   DockIt(row,b,Dock.Left);
   var quick=Line();quick.Margin=new Thickness(8,0,6,0);foreach(int n in new[]{0,4,12}){var im=ArtIcon(n,18);im.Margin=new Thickness(2,0,2,0);quick.Children.Add(im);}DockIt(row,quick,Dock.Left);
   var tray=Box(T(" ‹   Windows tray     3:45 PM ",11,white),ArtBrush("Tray-Background.png",G("19B7F1","1286E2","0D92EC","095BC9")));tray.Padding=new Thickness(7,0,7,0);DockIt(row,tray,Dock.Right);
   var tasks=Line();for(int j=0;j<(i==0?1:2);j++){var tab=Line();tab.Children.Add(ArtIcon(j==0?0:13,18));tab.Children.Add(T(j==0?"  My Computer":"  Notepad",11,white));var bt=MakeTaskButton(tab,j==0,new Thickness(4,0,4,0));bt.Width=122;bt.Margin=new Thickness(1,0,2,0);tasks.Children.Add(bt);}
   row.Children.Add(tasks);column.Children.Add(row);
   if(i==0){var real=new Grid{Background=B("222831"),Height=46};
    var c=Line();c.HorizontalAlignment=H.Center;var logo=T("⊞",28,B("46BAFF"),true);c.Children.Add(logo);foreach(int n in new[]{10,12,4,13}){var im=ArtIcon(n,26);im.Margin=new Thickness(12,0,0,0);c.Children.Add(im);}real.Children.Add(c);var time=T("⌃    ◉    3:45 PM     ",12,white);time.HorizontalAlignment=H.Right;real.Children.Add(time);column.Children.Add(real);}
  }
  surface.Measure(new Size(1360,305));surface.Arrange(new Rect(0,0,1360,305));surface.UpdateLayout();var bitmap=new RenderTargetBitmap(1360,305,96,96,PixelFormats.Pbgra32);bitmap.Render(surface);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var f=File.Create(Here("Taskbar-Comparison.png")))encoder.Save(f);
 }
 void Test(){
  Compare();
  if(desktopArt.Count!=7||shortcutArrows.Count!=(File.Exists(SpadesPath)?5:4))throw new Exception("Desktop slot count");
  foreach(int dpi in new[]{96,120}){
   foreach(bool full in new[]{true,false}){
    PaintDesktop(dpi,full);
    foreach(var pair in desktopArt){
     var pic=DesktopPng(pair.Key,dpi,full);
     int expectedPx=dpi==120||pair.Key=="Pinball"||pair.Key=="Solitaire"?40:32;
     if(pic==null||pair.Value.Source!=pic||pic.PixelWidth!=expectedPx)throw new Exception("Desktop "+pair.Key);
    }
    var expected=TryArtPng("Desktop-Recycle"+(full?"Full":"Empty")+"-"+((BitmapSource)desktopArt["Recycle"].Source).PixelWidth+".png");
    if(desktopArt["Recycle"].Source!=expected)throw new Exception("Recycle state");
    if(shortcutArrows.Any(a=>a.Source==null||((BitmapSource)a.Source).PixelWidth!=(dpi==96?12:15)))throw new Exception("Shortcut badge");
   }
  }
  var actual=ReadBin();PaintDesktop(120,actual.GetValueOrDefault());
  panel.Visibility=Visibility.Collapsed;taskKey.Visibility=Visibility.Collapsed;
  Render("Desktop-120dpi.png",1536,864,120);
  panel.Visibility=Visibility.Visible;taskKey.Visibility=Visibility.Visible;
  uiDpi=96;var normal=new Ridge(true,false,false);
  normal.timer.Stop();normal.PaintDesktop(96,binFull);
  normal.Render("Computer-Test.png");normal.start.Visibility=Visibility.Visible;normal.Render("Menu-Test.png");normal.HideStart();
  normal.panel.Visibility=Visibility.Collapsed;normal.taskKey.Visibility=Visibility.Collapsed;normal.Render("Desktop-96dpi.png",1536,864,96);
  uiDpi=120;start.Visibility=Visibility.Visible;Render("Menu-120dpi.png",1920,1020,120);Render("Laptop-120dpi.png",1536,864,120);HideStart();Render("Computer-120dpi.png",1920,1020,120);
  Nav("@help");Render("Help-120dpi.png",1536,864,120);
#if GITHUB_BUILD
  if(!stage.Children.OfType<TextBlock>().Any(t=>t.Text==Credit&&!t.IsHitTestVisible)||
     !strip.Children.OfType<TextBlock>().Any(t=>t.Text==Credit))throw new Exception("Missing GitHub credit");
#endif
  Nav("@plan");
#if GITHUB_BUILD
  if(!strip.Children.OfType<TextBlock>().Any(t=>t.Text==Credit))throw new Exception("Missing About credit");
#endif
  Travel(-1);if(loc!="@help")throw new Exception("History failed");Travel(1);if(loc!="@plan")throw new Exception("Forward failed");
  Zoom();Zoom();TogglePane();TogglePane();Render("Plan-Test.png");Render("Plan-120dpi.png",1920,1020,120);Nav(Home);SetView(1);SetView(2);SetView(0);
  ConfirmExit();Render("Exit-120dpi.png",1536,864,120);CancelExit();
  // The live XP bar strip: 1920 x 60 px at 125%, 30 DIP XP bar under an 18 DIP wallpaper slice.
  var lay=(DockPanel)Content;lay.Children.Remove(barPanel);var strip60=BandContent(barPanel);VisualTreeHelper.SetRootDpi(strip60,new DpiScale(1.25,1.25));strip60.Measure(new Size(1536,48));strip60.Arrange(new Rect(0,0,1536,48));strip60.UpdateLayout();
  var stripBmp=new RenderTargetBitmap(1920,60,120,120,PixelFormats.Pbgra32);stripBmp.Render(strip60);var stripEnc=new PngBitmapEncoder();stripEnc.Frames.Add(BitmapFrame.Create(stripBmp));using(var f=File.Create(Here("Band-120dpi.png")))stripEnc.Save(f);
  var flag=(Im)startButton.Child;Point origin=flag.TranslatePoint(new Point(0,0),startButton);
  var sample=String.Format(CultureInfo.InvariantCulture,"Start {0:0}x{1:0}, logo {2:0}x{3:0} at {4:0},{5:0}",startButton.ActualWidth*1.25,startButton.ActualHeight*1.25,flag.ActualWidth*1.25,flag.ActualHeight*1.25,origin.X*1.25,origin.Y*1.25);
  // The public build ships without the flag logo, so only check the logo when Start-Logo art is present.
  bool hasLogo=File.Exists(Here(System.IO.Path.Combine("Art","Start-Logo.png")));
  if(hasLogo?sample!="Start 120x42, logo 28x28 at 7,7":!sample.StartsWith("Start 120x42,"))throw new Exception(sample);
  foreach(string stem in new[]{"ShowDesktop","MyComputer","MyDocuments","Internet","Claude"})
   if(SizedArt("QuickLaunch-"+stem,16,false).PixelWidth!=20)throw new Exception("Quick Launch "+stem);
  foreach(string stem in new[]{"Left","Right"})if(SizedArt("Corner-Top-"+stem,8,false).PixelWidth!=10)throw new Exception("Corner "+stem);
  if(!Object.ReferenceEquals(TrayGlyph(false,true),TryArtPng("Tray-Chevron-20-Hover.png")))throw new Exception("Tray hover");
  string edition="Local build";
#if GITHUB_BUILD
  edition="GitHub build. Desktop, Help and About credits passed";
#endif
  File.WriteAllText(Here("Test-result.txt"),edition+Environment.NewLine+"History, view switching, zoom, folder pane, native Luna resources and rendering passed. Laptop panel matches: "+Laptop()+" / Render tier "+(RenderCapability.Tier>>16)+Environment.NewLine+"Round 16 passed at 96 and 120 DPI. Seven desktop icons, both bin states and "+shortcutArrows.Count+" shortcut badges. Live bin query "+(actual.HasValue?(actual.Value?"full":"empty"):"unavailable")+"."+Environment.NewLine+sample+". Quick Launch, tray hover and rounded corners passed.");
 }
 internal static void ActivateDesktop(){
  var panel=LaptopScreen();if(panel==null)return;
  using(var self=Process.GetCurrentProcess()){
   foreach(var p in Process.GetProcessesByName("WindowsXP"))using(p){
    try{
     if(p.Id==self.Id||p.SessionId!=self.SessionId)continue;
     // The first visible HWND can be the untitled topmost band. Identify the
     // actual desktop by process, title and panel even when it is minimized.
     IntPtr main=IntPtr.Zero;
     NativeBars.EnumWindows((h,unused)=>{
      uint pid;NativeBars.GetWindowThreadProcessId(h,out pid);
      if(pid!=p.Id||!NativeBars.IsWindowVisible(h)||NativeBars.MonitorFromWindow(h,2)!=panel.Handle)return true;
      var label=new StringBuilder(128);GetWindowText(h,label,128);
      if(label.ToString()!="Windows XP")return true;
      main=h;return false;
     },IntPtr.Zero);
     if(main==IntPtr.Zero)continue;
     NativeBars.ShowWindow(main,9);
     bool focused=SetForegroundWindow(main);
     Log("EXIT restored existing desktop, focus "+focused);return;
    }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   }
  }
 }
 internal static void RunDesktop(string[] args){
  try{
   bool test=testing=args.Contains("--test")||args.Contains("--bench")||args.Contains("--icons");
   if(!test)RepairNativeAtStartup();
   if(!test&&!AwaitPanel()){Log("EXIT CMN15F5 missing at startup after 9s or display unavailable");return;}
   AppDomain.CurrentDomain.UnhandledException+=(s,e)=>RestoreNativeBar();AppDomain.CurrentDomain.ProcessExit+=(s,e)=>RestoreNativeBar();
   var app=new Application();app.DispatcherUnhandledException+=(s,e)=>RestoreNativeBar();
   var luna=new ResourceDictionary{Source=new Uri("pack://application:,,,/PresentationFramework.Luna;v4.0.0.0;31bf3856ad364e35;component/themes/luna.normalcolor.xaml",UriKind.Absolute)};
   app.Resources.MergedDictionaries.Add(luna);
   var imageStyle=new Style(typeof(Im));imageStyle.Setters.Add(new Setter(RenderOptions.BitmapScalingModeProperty,BitmapScalingMode.HighQuality));imageStyle.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty,true));app.Resources[typeof(Im)]=imageStyle;
   app.Resources[SystemColors.ControlBrushKey]=paper;app.Resources[SystemColors.HighlightBrushKey]=select;app.Resources[SystemColors.HighlightTextBrushKey]=white;
   app.Resources[SystemColors.MenuBrushKey]=white;app.Resources[SystemColors.WindowBrushKey]=white;app.Resources[SystemColors.MenuTextBrushKey]=Brushes.Black;app.Resources[SystemColors.WindowTextBrushKey]=Brushes.Black;
   if(args.Contains("--icons")){ExportIcons();return;}Art();TrackPopups();if(!test){signinStart=args.Contains("--signin");var ps=Array.IndexOf(args,"--saver");if(ps>=0&&ps+1<args.Length)previewSaver=args[ps+1];try{splash=XPScreen(true,null);splashAt=DateTime.Now;splashUp=true;splash.Closed+=(s2,e2)=>splashUp=false;splash.Show();}catch(Exception ex){Log("SPLASH failed "+ex.GetType().Name);splash=null;}}var instance=new Ridge(test,args.Contains("--plan"),args.Contains("--signin"));
   if(test){if(args.Contains("--bench"))instance.RunBench();else instance.Test();app.Shutdown();}else app.Run(instance);
  }catch(Exception ex){RestoreNativeBar();Log("EXIT "+ex.GetType().Name);try{File.WriteAllText(Here("WindowsXP-error.txt"),ex.ToString());}catch{}Environment.ExitCode=1;}
 }


 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr w);
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]static extern void SHCreateItemFromParsingName(string path,IntPtr pbc,[MarshalAs(UnmanagedType.LPStruct)]Guid riid,[MarshalAs(UnmanagedType.Interface)]out IShellItemImageFactory item);
 [DllImport("gdi32.dll")]static extern int GetObject(IntPtr h,int size,ref BITMAPINFO_BM bm);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
}
// "Comet Run" - an original pinball table (own layout, art and rules) for the Windows XP Games menu.
// Keys: Z / Left Shift / Left arrow = left flipper, / or M / Right Shift / Right arrow = right flipper,
// hold Space or Down to pull the plunger and release to launch, F2 = new game. Mouse buttons also flip.
sealed class PinballGame {
 const double TW=420,TH=680,BR=8,G=0.085,MaxV=13,FL=70,FR=7;
 struct Seg{public Point A,B;public double E;public int Kick;public Seg(double ax,double ay,double bx,double by,double e,int kick){A=new Point(ax,ay);B=new Point(bx,by);E=e;Kick=kick;}}
 sealed class Bumper{public Point C;public double R;public System.Windows.Shapes.Ellipse Shape;public int Flash;}
 sealed class Flipper{public Point P;public bool Right;public double A,Prev,Rest,Up;public bool Held;public System.Windows.Shapes.Line Shape;
  public Point Dir(double a){return new Point((Right?-1:1)*Math.Cos(a),Math.Sin(a));}
  public Point Tip(double a){var d=Dir(a);return new Point(P.X+d.X*FL,P.Y+d.Y*FL);}}
 readonly List<Seg> walls=new List<Seg>();readonly List<Bumper> bumpers=new List<Bumper>();
 readonly Flipper left,right;readonly bool[] lanes=new bool[3];readonly System.Windows.Shapes.Ellipse[] laneLights=new System.Windows.Shapes.Ellipse[3];
 readonly Canvas table=new Canvas{Width=TW,Height=TH,ClipToBounds=true};
 readonly System.Windows.Shapes.Ellipse ball;readonly System.Windows.Shapes.Rectangle plungerShape;
 TextBlock scoreText,infoText,ballText;readonly Window win;readonly string highFile;
 Point pos,vel;bool inPlay,ballLive,charging,gameOver=true;double charge;int score,high,ballsLeft,mult=1,slingFlash;
 readonly System.Windows.Shapes.Line[] slingShapes=new System.Windows.Shapes.Line[2];
 TimeSpan last=TimeSpan.Zero;double acc;
 static Brush Hex(string h){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+h));b.Freeze();return b;}
 static Brush Radial(string a,string b){var g=new RadialGradientBrush{GradientOrigin=new Point(.35,.3)};g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#"+a),0));g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#"+b),1));g.Freeze();return g;}

 public static void Open(Window owner,string dataDir){var p=new PinballGame(owner,dataDir);p.win.Show();p.win.Activate();}

 PinballGame(Window owner,string dataDir){
  highFile=Path.Combine(dataDir,"Pinball-High.txt");int.TryParse(File.Exists(highFile)?File.ReadAllText(highFile).Trim():"0",out high);
  // night-sky table
  var sky=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x2A,0x0B,0x52),0));sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x4E,0x1D,0x86),.55));sky.GradientStops.Add(new GradientStop(Color.FromRgb(0x16,0x05,0x2E),1));sky.Freeze();table.Background=sky;
  var rnd=new Random(7);for(int i=0;i<70;i++){double s=rnd.NextDouble()*2+0.6;var st=new System.Windows.Shapes.Ellipse{Width=s,Height=s,Fill=Brushes.White,Opacity=.35+rnd.NextDouble()*.5};Canvas.SetLeft(st,rnd.NextDouble()*TW);Canvas.SetTop(st,rnd.NextDouble()*TH*.8);table.Children.Add(st);}
  var title=new TextBlock{Text="COMET RUN",FontFamily=new FontFamily("Trebuchet MS"),FontSize=30,FontWeight=FontWeights.Bold,FontStyle=FontStyles.Italic,Foreground=Hex("C9A8FF"),Opacity=.45};Canvas.SetLeft(title,118);Canvas.SetTop(title,330);table.Children.Add(title);
  // comet trail decoration
  var trail=new System.Windows.Shapes.Path{Data=Geometry.Parse("M70,380 Q150,330 250,360"),Stroke=Hex("FFB347"),StrokeThickness=2,Opacity=.35,StrokeDashArray=new DoubleCollection(new double[]{4,4})};table.Children.Add(trail);
  // walls (outer shell, top arch, plunger lane, funnel)
  double[] arch={20,600, 20,130, 34,82, 70,44, 130,22, 290,22, 350,44, 386,80, 400,130, 400,660};
  for(int i=0;i+3<arch.Length;i+=2)walls.Add(new Seg(arch[i],arch[i+1],arch[i+2],arch[i+3],.55,0));
  walls.Add(new Seg(372,660,372,215,.5,0));          // plunger lane inner wall
  walls.Add(new Seg(372,660,400,660,.2,0));          // plunger floor
  walls.Add(new Seg(356,66,400,110,.4,0));           // deflector that turns a launched ball left
  walls.Add(new Seg(20,470,108,548,.5,0));walls.Add(new Seg(372,470,292,548,.5,0)); // inlane guides to the flippers
  walls.Add(new Seg(20,600,108,548,.3,0));walls.Add(new Seg(372,600,292,548,.3,0));
  // slingshots (kicking walls) above each flipper
  walls.Add(new Seg(64,408,92,476,.6,1));walls.Add(new Seg(328,408,300,476,.6,1));
  walls.Add(new Seg(64,408,64,450,.4,0));walls.Add(new Seg(328,408,328,450,.4,0));
  // top lane dividers
  foreach(var x in new double[]{125,175,225,275})walls.Add(new Seg(x,52,x,92,.4,0));
  var wallBrush=Hex("D6BCFF");
  foreach(var w in walls){var ln=new System.Windows.Shapes.Line{X1=w.A.X,Y1=w.A.Y,X2=w.B.X,Y2=w.B.Y,Stroke=w.Kick>0?Hex("FF7A3D"):wallBrush,StrokeThickness=w.Kick>0?5:3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};table.Children.Add(ln);if(w.Kick>0){if(slingShapes[0]==null)slingShapes[0]=ln;else slingShapes[1]=ln;}}
  // rollover lane lights
  for(int i=0;i<3;i++){var l=new System.Windows.Shapes.Ellipse{Width=14,Height=14,Fill=Hex("33406E"),Stroke=Hex("8FB6FF"),StrokeThickness=1};Canvas.SetLeft(l,150+i*50-7);Canvas.SetTop(l,66);table.Children.Add(l);laneLights[i]=l;}
  // bumpers: planet-like pop bumpers
  AddBumper(150,180,24,"FFD36B","D86A00");AddBumper(250,180,24,"7FE0FF","0A6FC2");AddBumper(200,260,26,"C99BFF","5B2AA8");AddBumper(110,290,16,"8CF08C","1D8A2E");AddBumper(290,290,16,"FF9BB0","B8274A");
  // flippers
  left=new Flipper{P=new Point(108,556),Right=false,Rest=.50,Up=-.45};right=new Flipper{P=new Point(292,556),Right=true,Rest=.50,Up=-.45};
  foreach(var f in new[]{left,right}){f.A=f.Prev=f.Rest;f.Shape=new System.Windows.Shapes.Line{Stroke=Radial("FFFFFF","E0412B"),StrokeThickness=FR*2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};table.Children.Add(f.Shape);}
  plungerShape=new System.Windows.Shapes.Rectangle{Width=20,Height=60,Fill=Hex("C9CED8"),Stroke=Hex("6B7280"),RadiusX=3,RadiusY=3};Canvas.SetLeft(plungerShape,376);table.Children.Add(plungerShape);
  ball=new System.Windows.Shapes.Ellipse{Width=BR*2,Height=BR*2,Fill=Radial("FFFFFF","7A8494"),Effect=new DropShadowEffect{BlurRadius=4,ShadowDepth=2,Opacity=.6}};table.Children.Add(ball);
  // classic pinball window: menu bar, table on the left, dark lit score panel on the right
  Func<string,double,Brush,TextBlock> lcd=(t,sz,br)=>new TextBlock{Text=t,FontFamily=new FontFamily("Consolas"),FontSize=sz,FontWeight=FontWeights.Bold,Foreground=br,TextWrapping=TextWrapping.Wrap,Effect=new DropShadowEffect{Color=((SolidColorBrush)br).Color,BlurRadius=8,ShadowDepth=0,Opacity=.8}};
  Func<UIElement,double,Border> bay=(c,h)=>new Border{Child=c,Background=Hex("05030C"),BorderBrush=Hex("6E6A7A"),BorderThickness=new Thickness(3),Margin=new Thickness(0,0,0,8),Padding=new Thickness(8,6,8,6),Height=h};
  var logo=new StackPanel{VerticalAlignment=V.Center};
  var lt=new TextBlock{Text="COMET",FontFamily=new FontFamily("Trebuchet MS"),FontSize=34,FontWeight=FontWeights.Black,FontStyle=FontStyles.Italic,Foreground=Radial("FFE7A8","FF7A1A"),HorizontalAlignment=H.Center};
  var lt2=new TextBlock{Text="RUN",FontFamily=new FontFamily("Trebuchet MS"),FontSize=34,FontWeight=FontWeights.Black,FontStyle=FontStyles.Italic,Foreground=Radial("E9D6FF","8E4BE0"),HorizontalAlignment=H.Center,Margin=new Thickness(0,-12,0,0)};
  var tail=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,10 Q60,-4 130,4"),Stroke=Hex("FFB347"),StrokeThickness=3,StrokeDashArray=new DoubleCollection(new double[]{3,2}),HorizontalAlignment=H.Center,Margin=new Thickness(0,4,0,0)};
  logo.Children.Add(lt);logo.Children.Add(lt2);logo.Children.Add(tail);
  ballText=lcd("1",26,Hex("FFB020"));scoreText=lcd("0",26,Hex("FFB020"));scoreText.HorizontalAlignment=H.Right;scoreText.TextWrapping=TextWrapping.NoWrap;
  infoText=lcd("",15,Hex("B9A6FF"));
  var scoreRow=new DockPanel();var bb=new Border{Child=ballText,Background=Hex("05030C"),BorderBrush=Hex("6E6A7A"),BorderThickness=new Thickness(3),Width=44,Padding=new Thickness(8,4,4,4),Margin=new Thickness(0,0,6,0)};DockPanel.SetDock(bb,Dock.Left);scoreRow.Children.Add(bb);scoreRow.Children.Add(new Border{Child=scoreText,Background=Hex("05030C"),BorderBrush=Hex("6E6A7A"),BorderThickness=new Thickness(3),Padding=new Thickness(8,4,8,4)});scoreRow.Margin=new Thickness(0,0,0,8);
  var side=new StackPanel{Width=230,Margin=new Thickness(10)};
  side.Children.Add(bay(logo,170));side.Children.Add(scoreRow);side.Children.Add(bay(infoText,96));
  var help=lcd("Z    left flipper\n/    right flipper\nSpace  plunger\nF2   new game",12,Hex("8A84A8"));side.Children.Add(bay(help,96));
  var sideBox=new Border{Child=side,Background=new LinearGradientBrush(Color.FromRgb(0x3A,0x38,0x44),Color.FromRgb(0x1C,0x1B,0x22),90)};
  var menu=new Menu{Background=Hex("ECE9D8"),FontFamily=new FontFamily("Tahoma"),FontSize=11};
  Func<string,Action,string,MenuItem> mi=(h,a,g)=>{var m=new MenuItem{Header=h,InputGestureText=g};if(a!=null)m.Click+=(s,e)=>a();return m;};
  var mGame=new MenuItem{Header="_Game"};mGame.Items.Add(mi("_New Game",NewGame,"F2"));mGame.Items.Add(new Separator());mGame.Items.Add(mi("E_xit",()=>win.Close(),""));
  var mOpt=new MenuItem{Header="_Options"};var mHigh=mi("_Reset High Score",()=>{high=0;try{File.WriteAllText(highFile,"0");}catch{}},"");mOpt.Items.Add(mHigh);
  var mHelp=new MenuItem{Header="_Help"};mHelp.Items.Add(mi("_Controls",()=>MessageBox.Show(win,"Z or Left Shift: left flipper\n/ or Right Shift: right flipper\nHold Space: pull the plunger, release to launch\nF2: new game\n\nBumpers 100, slingshots 50, top lights 500.\nLight all three for +2,000 and a higher multiplier.","Comet Run"),""));
  menu.Items.Add(mGame);menu.Items.Add(mOpt);menu.Items.Add(mHelp);
  var tableHost=new Border{Child=new Viewbox{Child=table,Stretch=Stretch.Uniform},Background=Brushes.Black,Padding=new Thickness(6)};
  var dock=new DockPanel{Background=Brushes.Black};DockPanel.SetDock(menu,Dock.Top);dock.Children.Add(menu);DockPanel.SetDock(sideBox,Dock.Right);dock.Children.Add(sideBox);dock.Children.Add(tableHost);
  win=new Window{Title="Comet Run Pinball",Content=dock,Width=740,Height=Math.Min(820,SystemParameters.WorkArea.Height-20),WindowStartupLocation=WindowStartupLocation.CenterScreen,Owner=owner,ShowInTaskbar=true};
  win.KeyDown+=(s,e)=>Key(e.Key,true);win.KeyUp+=(s,e)=>Key(e.Key,false);
  win.MouseDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Left)left.Held=true;else if(e.ChangedButton==MouseButton.Right)right.Held=true;};
  win.MouseUp+=(s,e)=>{if(e.ChangedButton==MouseButton.Left)left.Held=false;else if(e.ChangedButton==MouseButton.Right)right.Held=false;};
  EventHandler tick=(s,e)=>Frame(((RenderingEventArgs)e).RenderingTime);
  CompositionTarget.Rendering+=tick;win.Closed+=(s,e)=>{CompositionTarget.Rendering-=tick;SaveHigh();};
  NewGame();
 }
 void AddBumper(double x,double y,double r,string a,string b){var e=new System.Windows.Shapes.Ellipse{Width=r*2,Height=r*2,Fill=Radial(a,b),Stroke=Brushes.White,StrokeThickness=2};Canvas.SetLeft(e,x-r);Canvas.SetTop(e,y-r);table.Children.Add(e);bumpers.Add(new Bumper{C=new Point(x,y),R=r,Shape=e});}
 void Key(Key k,bool down){
  if(k==System.Windows.Input.Key.Z||k==System.Windows.Input.Key.LeftShift||k==System.Windows.Input.Key.Left)left.Held=down;
  else if(k==System.Windows.Input.Key.OemQuestion||k==System.Windows.Input.Key.M||k==System.Windows.Input.Key.RightShift||k==System.Windows.Input.Key.Right)right.Held=down;
  else if(k==System.Windows.Input.Key.Space||k==System.Windows.Input.Key.Down){if(gameOver&&down){NewGame();return;}if(down){if(!charging&&!inPlay)charging=true;}else if(charging){charging=false;if(!inPlay&&ballLive&&pos.X>372){vel=new Point(0,-(3+charge*10.5));inPlay=true;}charge=0;}}
  else if(k==System.Windows.Input.Key.F2&&down)NewGame();
 }
 void NewGame(){SaveHigh();score=0;ballsLeft=3;mult=1;gameOver=false;for(int i=0;i<3;i++)lanes[i]=false;ServeBall();}
 void ServeBall(){pos=new Point(386,631);vel=new Point(0,0);inPlay=false;ballLive=true;charge=0;}
 void SaveHigh(){if(score>high){high=score;try{File.WriteAllText(highFile,high.ToString());}catch{}}}
 void Frame(TimeSpan now){
  if(last==TimeSpan.Zero){last=now;return;}double dt=(now-last).TotalSeconds;last=now;if(dt>0.1)dt=0.1;acc+=dt*120;
  while(acc>=1){acc-=1;Step();}
  Draw();
 }
 void Step(){
  if(charging){charge=Math.Min(1,charge+0.012);}
  foreach(var f in new[]{left,right}){f.Prev=f.A;double target=f.Held?f.Up:f.Rest;double sp=f.Held?0.32:0.16;if(f.A>target)f.A=Math.Max(target,f.A-sp);else f.A=Math.Min(target,f.A+sp);}
  if(!ballLive||gameOver)return;
  if(!inPlay&&pos.X>372){pos=new Point(386,631+charge*20);vel=new Point(0,0);return;}
  const int sub=4;
  for(int k=0;k<sub;k++){
   double fr=(k+1.0)/sub;
   vel=new Point(vel.X,vel.Y+G/sub);
   pos=new Point(pos.X+vel.X/sub,pos.Y+vel.Y/sub);
   foreach(var w in walls)HitSeg(w.A,w.B,0,w.E,w.Kick,new Point(0,0),new Point(0,0));
   foreach(var b in bumpers){double dx=pos.X-b.C.X,dy=pos.Y-b.C.Y,d=Math.Sqrt(dx*dx+dy*dy);if(d<b.R+BR&&d>0){double nx=dx/d,ny=dy/d;pos=new Point(b.C.X+nx*(b.R+BR+0.5),b.C.Y+ny*(b.R+BR+0.5));double vn=vel.X*nx+vel.Y*ny;if(vn<0)vel=new Point(vel.X-2*vn*nx,vel.Y-2*vn*ny);vel=new Point(vel.X+nx*3.2,vel.Y+ny*3.2);b.Flash=10;Add(100);}}
   foreach(var f in new[]{left,right}){
    double a0=f.Prev+(f.A-f.Prev)*(fr-1.0/sub),a1=f.Prev+(f.A-f.Prev)*fr;
    Point p0=f.Tip(a0),p1=f.Tip(a1);
    HitSeg(f.P,f.Tip(a1),FR,0.35,0,new Point(p1.X-p0.X,p1.Y-p0.Y),f.P);
   }
  }
  double sp2=Math.Sqrt(vel.X*vel.X+vel.Y*vel.Y);if(sp2>MaxV)vel=new Point(vel.X/sp2*MaxV,vel.Y/sp2*MaxV);
  // rollover lanes at the top
  if(pos.Y>60&&pos.Y<90&&vel.Y>0){for(int i=0;i<3;i++){if(Math.Abs(pos.X-(150+i*50))<20&&!lanes[i]){lanes[i]=true;Add(500);}}
   if(lanes[0]&&lanes[1]&&lanes[2]){for(int i=0;i<3;i++)lanes[i]=false;mult=Math.Min(5,mult+1);Add(2000);}}
  if(inPlay&&pos.X<372&&pos.Y<215)inPlay=true;
  if(pos.Y>TH+20){ballsLeft--;mult=1;if(ballsLeft<=0){gameOver=true;ballLive=false;SaveHigh();}else ServeBall();}
 }
 // Ball against a segment (or a capsule of radius rad); tipVel is the moving tip's velocity for flippers.
 void HitSeg(Point a,Point b,double rad,double e,int kick,Point tipVel,Point pivot){
  double abx=b.X-a.X,aby=b.Y-a.Y,len2=abx*abx+aby*aby;double t=len2>0?((pos.X-a.X)*abx+(pos.Y-a.Y)*aby)/len2:0;t=Math.Max(0,Math.Min(1,t));
  double cx=a.X+abx*t,cy=a.Y+aby*t,dx=pos.X-cx,dy=pos.Y-cy,d=Math.Sqrt(dx*dx+dy*dy),min=BR+rad;
  if(d>=min||d==0)return;
  double nx=dx/d,ny=dy/d;pos=new Point(cx+nx*(min+0.2),cy+ny*(min+0.2));
  double svx=tipVel.X*t,svy=tipVel.Y*t; // surface velocity grows from the pivot to the tip
  double rvx=vel.X-svx,rvy=vel.Y-svy,vn=rvx*nx+rvy*ny;
  if(vn<0){rvx-=(1+e)*vn*nx;rvy-=(1+e)*vn*ny;rvx*=0.995;rvy*=0.995;}
  vel=new Point(rvx+svx,rvy+svy);
  if(kick>0&&vn<-1.0){vel=new Point(vel.X+nx*4,vel.Y+ny*4);slingFlash=8;Add(50);}
 }
 void Add(int pts){if(!gameOver)score+=pts*mult;}
 void Draw(){
  Canvas.SetLeft(ball,pos.X-BR);Canvas.SetTop(ball,pos.Y-BR);ball.Visibility=ballLive?Visibility.Visible:Visibility.Hidden;
  foreach(var f in new[]{left,right}){var tip=f.Tip(f.A);f.Shape.X1=f.P.X;f.Shape.Y1=f.P.Y;f.Shape.X2=tip.X;f.Shape.Y2=tip.Y;}
  foreach(var b in bumpers){if(b.Flash>0){b.Flash--;b.Shape.StrokeThickness=5;b.Shape.Stroke=Brushes.Yellow;}else{b.Shape.StrokeThickness=2;b.Shape.Stroke=Brushes.White;}}
  if(slingFlash>0)slingFlash--;foreach(var sl in slingShapes)if(sl!=null)sl.StrokeThickness=slingFlash>0?8:5;
  for(int i=0;i<3;i++)laneLights[i].Fill=lanes[i]?Hex("FFE14D"):Hex("33406E");
  Canvas.SetTop(plungerShape,640+charge*20);
  scoreText.Text=score.ToString();ballText.Text=gameOver?"-":(4-ballsLeft).ToString();
  infoText.Text=gameOver?"GAME OVER\nF2 starts new game\nHigh "+Math.Max(high,score):(inPlay?(mult>1?"Multiplier x"+mult+"\n":"")+"High "+Math.Max(high,score):"Hold Space\nto launch\nHigh "+Math.Max(high,score));
 }
}

[ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItemImageFactory{[PreserveSig]int GetImage(SZ size,int flags,out IntPtr phbm);}
[StructLayout(LayoutKind.Sequential)]struct SZ{public int cx,cy;}
[StructLayout(LayoutKind.Sequential)]struct BITMAPINFO_BM{public int bmType,bmWidth,bmHeight,bmWidthBytes;public ushort bmPlanes,bmBitsPixel;public IntPtr bmBits;}

// "Solitaire" - an original Klondike game (own card faces and comet card back) for the Windows XP Games menu.
// Drag cards, double-click to send a card home, click the deck to deal. Standard Klondike scoring.
sealed class SolitaireGame {
 const double CW=71,CH=96,GAP=11,TOP=10,ROWY=124,FAN=16,FANDOWN=4;
 sealed class Card{public int Suit,Rank;public bool Up;public Border V;public bool Red{get{return Suit==1||Suit==2;}}}
 static readonly string[] SuitGlyph={"\u2663","\u2666","\u2665","\u2660"};static readonly string[] RankText={"","A","2","3","4","5","6","7","8","9","10","J","Q","K"};
 readonly List<Card> stock=new List<Card>(),waste=new List<Card>();readonly List<Card>[] found=new List<Card>[4],tab=new List<Card>[7];
 readonly Canvas felt=new Canvas{Width=GAP*8+CW*7,Height=520,ClipToBounds=true};readonly TextBlock status=new TextBlock{FontFamily=new FontFamily("Tahoma"),FontSize=11,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,2,8,2)};
 readonly Window win;readonly DispatcherTimer clock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};int score,seconds;bool drawThree,started,won;
 List<Card> drag;List<Card> dragFrom;Point dragStart,grabOffset;bool moved;
 static Brush Hex(string h){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+h));b.Freeze();return b;}
 public static void Open(Window owner){var g=new SolitaireGame(owner);g.win.Show();g.win.Activate();}
 SolitaireGame(Window owner){
  for(int i=0;i<4;i++)found[i]=new List<Card>();for(int i=0;i<7;i++)tab[i]=new List<Card>();
  felt.Background=Hex("2E7D32");
  // empty-slot outlines
  for(int i=0;i<7;i++){if(i==1||i==2)continue;var slot=new Border{Width=CW,Height=CH,CornerRadius=new CornerRadius(5),BorderBrush=Hex("1B5E20"),BorderThickness=new Thickness(2),Background=Hex("2A7330")};Canvas.SetLeft(slot,X(i));Canvas.SetTop(slot,TOP);felt.Children.Add(slot);}
  for(int i=0;i<7;i++){var slot=new Border{Width=CW,Height=CH,CornerRadius=new CornerRadius(5),BorderBrush=Hex("276B2B"),BorderThickness=new Thickness(1)};Canvas.SetLeft(slot,X(i));Canvas.SetTop(slot,ROWY);felt.Children.Add(slot);}
  var menu=new Menu{Background=Hex("FFFFFF"),FontFamily=new FontFamily("Tahoma"),FontSize=11};
  var mg=new MenuItem{Header="_Game"};var deal=new MenuItem{Header="_Deal",InputGestureText="F2"};deal.Click+=(s,e)=>Deal();mg.Items.Add(deal);mg.Items.Add(new Separator());
  var d3=new MenuItem{Header="Draw _Three",IsCheckable=true};d3.Click+=(s,e)=>{drawThree=d3.IsChecked;Deal();};mg.Items.Add(d3);mg.Items.Add(new Separator());
  var ex=new MenuItem{Header="E_xit"};ex.Click+=(s,e)=>win.Close();mg.Items.Add(ex);
  var mh=new MenuItem{Header="_Help"};var how=new MenuItem{Header="_How to Play"};how.Click+=(s,e)=>MessageBox.Show(win,"Build the four piles at the top up by suit, from Ace to King.\n\nIn the seven columns, stack cards down in alternating colours (red on black). Only a King can go in an empty column.\n\nClick the deck to turn cards over. Drag cards to move them; double-click a card to send it up to its pile.\n\nScore: +10 to a top pile, +5 from the deck to a column, +5 for turning a card over.","Solitaire");mh.Items.Add(how);
  menu.Items.Add(mg);menu.Items.Add(mh);
  var bar=new Border{Child=status,Background=Hex("ECE9D8"),BorderBrush=Hex("ACA899"),BorderThickness=new Thickness(0,1,0,0)};
  var dock=new DockPanel();DockPanel.SetDock(menu,Dock.Top);dock.Children.Add(menu);DockPanel.SetDock(bar,Dock.Bottom);dock.Children.Add(bar);
  dock.Children.Add(new Border{Background=Hex("2E7D32"),Child=new Viewbox{Child=felt,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top}});
  win=new Window{Title="Solitaire",Content=dock,Width=820,Height=Math.Min(700,SystemParameters.WorkArea.Height-20),WindowStartupLocation=WindowStartupLocation.CenterScreen,Owner=owner,ShowInTaskbar=true};
  win.KeyDown+=(s,e)=>{if(e.Key==Key.F2)Deal();};
  felt.MouseMove+=Move;felt.MouseLeftButtonUp+=Up;
  clock.Tick+=(s,e)=>{if(started&&!won){seconds++;ShowStatus();}};clock.Start();win.Closed+=(s,e)=>clock.Stop();
  Deal();
 }
 static double X(int col){return GAP+col*(CW+GAP);}
 Border Face(Card c){
  var b=new Border{Width=CW,Height=CH,CornerRadius=new CornerRadius(5),BorderBrush=Hex("555555"),BorderThickness=new Thickness(1),Cursor=Cursors.Hand,SnapsToDevicePixels=true};
  b.MouseLeftButtonDown+=(s,e)=>Down(c,e);return b;
 }
 void Paint(Card c){
  if(!c.Up){ // comet card back: deep blue with a golden comet and stars
   var g=new Grid();var back=new LinearGradientBrush(Color.FromRgb(0x2A,0x3F,0xB8),Color.FromRgb(0x14,0x1E,0x6E),60);back.Freeze();
   g.Children.Add(new Border{Margin=new Thickness(4),CornerRadius=new CornerRadius(3),Background=back,BorderBrush=Hex("C9D4FF"),BorderThickness=new Thickness(1)});
   var tail=new System.Windows.Shapes.Path{Data=Geometry.Parse("M14,74 Q30,52 50,30"),Stroke=Hex("FFC24A"),StrokeThickness=3,StrokeDashArray=new DoubleCollection(new double[]{2,1.5}),Opacity=.85};
   var head=new System.Windows.Shapes.Ellipse{Width=12,Height=12,Fill=Hex("FFF2B3"),Margin=new Thickness(45,24,0,0),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
   g.Children.Add(tail);g.Children.Add(head);
   foreach(var p in new[]{new Point(16,18),new Point(54,62),new Point(24,48),new Point(50,80)}){var st=new System.Windows.Shapes.Ellipse{Width=2.5,Height=2.5,Fill=Brushes.White,Margin=new Thickness(p.X,p.Y,0,0),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};g.Children.Add(st);}
   c.V.Background=Brushes.White;c.V.Child=g;return;}
  var ink=c.Red?Hex("D32F2F"):Hex("111111");var face=new Grid();
  Func<HorizontalAlignment,VerticalAlignment,bool,UIElement> corner=(h,v,flip)=>{var sp=new StackPanel{HorizontalAlignment=h,VerticalAlignment=v,Margin=new Thickness(4,2,4,2)};
   sp.Children.Add(new TextBlock{Text=RankText[c.Rank],FontFamily=new FontFamily("Arial"),FontWeight=FontWeights.Bold,FontSize=14,Foreground=ink,HorizontalAlignment=HorizontalAlignment.Center});
   sp.Children.Add(new TextBlock{Text=SuitGlyph[c.Suit],FontSize=12,Foreground=ink,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,-4,0,0)});
   if(flip){sp.RenderTransformOrigin=new Point(.5,.5);sp.RenderTransform=new RotateTransform(180);}return sp;};
  face.Children.Add(corner(HorizontalAlignment.Left,VerticalAlignment.Top,false));face.Children.Add(corner(HorizontalAlignment.Right,VerticalAlignment.Bottom,true));
  if(c.Rank>10){ // court cards: framed panel with a large letter and suit (own simple design)
   var panel=new Border{Margin=new Thickness(16,14,16,14),CornerRadius=new CornerRadius(3),BorderBrush=ink,BorderThickness=new Thickness(1),Background=c.Red?Hex("FFF1E6"):Hex("EEF2FF")};
   var st=new StackPanel{VerticalAlignment=VerticalAlignment.Center};st.Children.Add(new TextBlock{Text=RankText[c.Rank],FontFamily=new FontFamily("Georgia"),FontWeight=FontWeights.Bold,FontSize=26,Foreground=ink,HorizontalAlignment=HorizontalAlignment.Center});st.Children.Add(new TextBlock{Text=SuitGlyph[c.Suit],FontSize=16,Foreground=Hex("C8A400"),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,-6,0,0)});
   panel.Child=st;face.Children.Add(panel);}
  else face.Children.Add(new TextBlock{Text=SuitGlyph[c.Suit],FontSize=c.Rank==1?40:30,Foreground=ink,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
  c.V.Background=Brushes.White;c.V.Child=face;
 }
 void Deal(){
  foreach(var c in AllCards())felt.Children.Remove(c.V);stock.Clear();waste.Clear();foreach(var f in found)f.Clear();foreach(var t in tab)t.Clear();
  var deck=new List<Card>();for(int s=0;s<4;s++)for(int r=1;r<=13;r++)deck.Add(new Card{Suit=s,Rank=r});
  var rnd=new Random();for(int i=deck.Count-1;i>0;i--){int j=rnd.Next(i+1);var t=deck[i];deck[i]=deck[j];deck[j]=t;}
  foreach(var c in deck){c.V=Face(c);felt.Children.Add(c.V);}
  int k=0;for(int col=0;col<7;col++)for(int r=0;r<=col;r++){var c=deck[k++];c.Up=r==col;tab[col].Add(c);}
  while(k<deck.Count){var c=deck[k++];c.Up=false;stock.Add(c);}
  score=0;seconds=0;started=false;won=false;Layout();
 }
 IEnumerable<Card> AllCards(){foreach(var c in stock)yield return c;foreach(var c in waste)yield return c;foreach(var f in found)foreach(var c in f)yield return c;foreach(var t in tab)foreach(var c in t)yield return c;}
 void Layout(){
  int z=0;
  foreach(var c in stock){Place(c,X(0),TOP,z++);}
  int show=drawThree?3:1;for(int i=0;i<waste.Count;i++){int fromTop=waste.Count-1-i;double off=fromTop<show?(show-1-fromTop)*14:0;if(fromTop>=show)off=0;Place(waste[i],X(1)+off,TOP,z++);}
  for(int f=0;f<4;f++)foreach(var c in found[f])Place(c,X(3+f),TOP,z++);
  for(int t=0;t<7;t++){double y=ROWY;foreach(var c in tab[t]){Place(c,X(t),y,z++);y+=c.Up?FAN:FANDOWN;}}
  ShowStatus();
 }
 void Place(Card c,double x,double y,int z){if(c.V.Tag==null||(bool)c.V.Tag!=c.Up){Paint(c);c.V.Tag=c.Up;}Canvas.SetLeft(c.V,x);Canvas.SetTop(c.V,y);Panel.SetZIndex(c.V,z+10);}
 void ShowStatus(){status.Text=(won?"You won!   ":"")+"Score: "+score+"   Time: "+seconds;}
 List<Card> PileOf(Card c){if(stock.Contains(c))return stock;if(waste.Contains(c))return waste;foreach(var f in found)if(f.Contains(c))return f;foreach(var t in tab)if(t.Contains(c))return t;return null;}
 void Down(Card c,MouseButtonEventArgs e){
  e.Handled=true;if(won)return;var pile=PileOf(c);started=true;
  if(pile==stock){DrawFromStock();return;}
  if(e.ClickCount==2){if(SendHome(c))return;}
  if(!c.Up){if(tab.Contains(pile)&&pile[pile.Count-1]==c){c.Up=true;score+=5;Layout();}return;}
  if(pile==waste&&waste[waste.Count-1]!=c)return;
  if(found.Contains(pile)&&pile[pile.Count-1]!=c)return;
  int idx=pile.IndexOf(c);drag=pile.GetRange(idx,pile.Count-idx);dragFrom=pile;moved=false;
  dragStart=e.GetPosition(felt);grabOffset=new Point(dragStart.X-Canvas.GetLeft(c.V),dragStart.Y-Canvas.GetTop(c.V));felt.CaptureMouse();
  int z=1000;foreach(var d in drag)Panel.SetZIndex(d.V,z++);
 }
 void Move(object s,MouseEventArgs e){
  if(drag==null)return;var p=e.GetPosition(felt);if(Math.Abs(p.X-dragStart.X)+Math.Abs(p.Y-dragStart.Y)>3)moved=true;
  double y=p.Y-grabOffset.Y;foreach(var d in drag){Canvas.SetLeft(d.V,p.X-grabOffset.X);Canvas.SetTop(d.V,y);y+=FAN;}
 }
 void Up(object s,MouseButtonEventArgs e){
  if(drag==null)return;felt.ReleaseMouseCapture();var cards=drag;var from=dragFrom;drag=null;
  if(moved){double cx=Canvas.GetLeft(cards[0].V)+CW/2,cy=Canvas.GetTop(cards[0].V)+CH/2;
   List<Card> best=null;double bestD=double.MaxValue;
   for(int f=0;f<4;f++){double d=Dist(cx,cy,X(3+f)+CW/2,TOP+CH/2);if(d<bestD&&d<CW){bestD=d;best=found[f];}}
   for(int t=0;t<7;t++){double ty=ROWY;foreach(var c in tab[t])ty+=c.Up?FAN:FANDOWN;if(tab[t].Count>0)ty-=tab[t][tab[t].Count-1].Up?FAN:FANDOWN;double d=Dist(cx,cy,X(t)+CW/2,ty+CH/2);if(d<bestD&&d<CW*1.1){bestD=d;best=tab[t];}}
   if(best!=null&&best!=from&&Legal(cards,best)){MoveCards(cards,from,best);return;}}
  Layout();
 }
 static double Dist(double ax,double ay,double bx,double by){return Math.Sqrt((ax-bx)*(ax-bx)+(ay-by)*(ay-by));}
 bool Legal(List<Card> cards,List<Card> to){
  var c=cards[0];
  if(found.Contains(to)){if(cards.Count!=1)return false;if(to.Count==0)return c.Rank==1;var t=to[to.Count-1];return t.Suit==c.Suit&&c.Rank==t.Rank+1;}
  if(to.Count==0)return c.Rank==13;var top=to[to.Count-1];return top.Up&&top.Red!=c.Red&&c.Rank==top.Rank-1;
 }
 void MoveCards(List<Card> cards,List<Card> from,List<Card> to){
  foreach(var c in cards)from.Remove(c);to.AddRange(cards);
  if(found.Contains(to))score+=10;else if(from==waste)score+=5;else if(found.Contains(from))score=Math.Max(0,score-15);
  if(tab.Contains(from)&&from.Count>0&&!from[from.Count-1].Up){from[from.Count-1].Up=true;score+=5;}
  if(found.All(f=>f.Count==13)){won=true;Layout();MessageBox.Show(win,"Congratulations, you won!\n\nScore "+score+" in "+seconds+" seconds.\nPress F2 to deal again.","Solitaire");return;}
  Layout();
 }
 bool SendHome(Card c){var pile=PileOf(c);if(pile==null||!c.Up||pile[pile.Count-1]!=c)return false;var one=new List<Card>{c};foreach(var f in found)if(f!=pile&&Legal(one,f)){MoveCards(one,pile,f);return true;}return false;}
 void DrawFromStock(){
  if(stock.Count==0){waste.Reverse();foreach(var c in waste)c.Up=false;stock.AddRange(waste);waste.Clear();score=Math.Max(0,score-(drawThree?0:100));Layout();return;}
  int n=drawThree?3:1;for(int i=0;i<n&&stock.Count>0;i++){var c=stock[stock.Count-1];stock.RemoveAt(stock.Count-1);c.Up=true;waste.Add(c);}Layout();
 }
}
