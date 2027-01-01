using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Globalization;
using System.Collections.Generic;

partial class VrcApp {
 Window win;
 Prefs p=new Prefs();
 World current;
 string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VRC Random","settings.json");
 Random random=new Random();
 bool busy,updating,testing=false;
 int page;
 DispatcherTimer poll=new DispatcherTimer();
 T Find<T>(string name) where T:class {return win.FindName(name) as T;}
 Button B(string n){return Find<Button>(n);}
 TextBlock Txt(string n){return Find<TextBlock>(n);}
 void Note(string s){Txt("notice").Text=s;Txt("notice").Visibility=String.IsNullOrEmpty(s)?Visibility.Collapsed:Visibility.Visible;}
 void Save(){CountPool();try{Data.Write(file,p);}catch{Note("Не удалось сохранить настройки. Проверь доступ к папке приложения.");}}
 void Tab(int i){
  page=i;Note("");Find<ScrollViewer>("scroll").ScrollToTop();
  for(int j=0;j<4;j++){Find<FrameworkElement>("page"+j).Visibility=i==j?Visibility.Visible:Visibility.Collapsed;StyleButton(B("tab"+j),j==i);}
  if(i>=2)Rows();
 }
 void StyleButton(Button b,bool state){
  b.Background=state?Brushes.White:new SolidColorBrush(Color.FromRgb(28,28,32));
  b.Foreground=state?Brushes.Black:Brushes.White;
 }
 void Rows(){
  bool black=page==3;
  var list=black?p.Blocked:p.History;
  var panel=Find<StackPanel>(black?"blacklist":"history");
  panel.Children.Clear(); B("clear").IsEnabled=p.History.Count>0;
  if(list.Count==0)panel.Children.Add(new TextBlock{Text=black?"Чёрный список пуст":"История пуста",Margin=new Thickness(0,20,0,0)});
  foreach(var w in list){
   var row=new DockPanel{Margin=new Thickness(0,0,0,8)};
   bool blocked=p.Blocked.Any(x=>x.Id==w.Id);
   var action=new Button{Content=black?"Удалить":blocked?"Заблокирован":"В чёрный список",IsEnabled=black||!blocked};
   action.Click+=(s,e)=>{if(black)p.Blocked.RemoveAll(x=>x.Id==w.Id);else Block(w);Save();Rows();Buttons();};
   DockPanel.SetDock(action,Dock.Right);row.Children.Add(action);
   var link=new Button{Content="Ссылка",Margin=new Thickness(5,0,6,0)};
   link.Click+=(s,e)=>Copy(w);DockPanel.SetDock(link,Dock.Right);row.Children.Add(link);
   row.Children.Add(new TextBlock{Text=w.Name,ToolTip=w.Id,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
   panel.Children.Add(row);
  }
 }
 void Block(World w){if(!p.Blocked.Any(x=>x.Id==w.Id))p.Blocked.Insert(0,w);}
 void Copy(World w){try{Clipboard.SetText(w.Url);Note("Ссылка на мир скопирована.");}catch{Note("Буфер обмена занят. Попробуй ещё раз.");}}
 void Buttons(){
  B("copy").IsEnabled=current!=null;
  bool blocked=current!=null&&p.Blocked.Any(w=>w.Id==current.Id);
  B("ban").IsEnabled=current!=null&&!blocked;
  B("ban").Content=blocked?"В чёрном списке":"В чёрный список";
 }
 bool Running(){
  if(testing)return false;
  try{var games=Process.GetProcessesByName("VRChat");try{return games.Length==1&&games[0].MainWindowHandle!=IntPtr.Zero;}finally{foreach(var g in games)g.Dispose();}}catch{return false;}
 }
 bool collecting,ready,stop;
 int step,rounds;
 void CountPool(){
  if(testing)return;
  var pool=Data.Pool(p,current);
  Txt("pool").Text=Data.DiskError?"Ошибка записи или чтения базы":!ready?"Загрузка базы…":"В базе: "+pool.Examined.ToString("N0")+"   ·   Подходит: "+pool.Worlds.Count.ToString("N0")+(collecting?"   ·   "+step+"/"+rounds:"");
 }
 async void Collect(int count){
  if(collecting){stop=true;B("more").Content="Остановка…";return;}
  collecting=true;stop=false;step=0;rounds=count;B("more").Content="Остановить";CountPool();
  int before=Data.Count;
  try{
   await Data.Expand(p,count,n=>{step=n;CountPool();},()=>win.IsVisible&&!stop);
   if(!busy&&page==0)Note("Добавлено новых миров: "+(Data.Count-before)+".");
  }catch{Note(Data.Paused?"VRClist ограничил запросы. Доступна локальная база.":"Обновление прервано. Проверь подключение к VRClist.");}
  finally{collecting=false;B("more").Content="Расширить базу";CountPool();}
 }
 async void Startup(){
  B("more").IsEnabled=false;
  try{await Data.Open();}catch{Note("Не удалось открыть базу.");}
  ready=true;B("more").IsEnabled=true;CountPool();Status();
  RefreshCatalog();
 }
 bool updatingCatalog;
 void CatalogStatus(string text){
  Txt("sync").Text=text;
  Txt("sync").Visibility=String.IsNullOrEmpty(text)?Visibility.Collapsed:Visibility.Visible;
 }
 async void RefreshCatalog(){
  if(!ready||updatingCatalog||collecting)return;
  updatingCatalog=true;B("more").IsEnabled=false;
  var label=Txt("sync");
  label.Visibility=Visibility.Visible;
  label.Text="Проверяем каталог…";
  Txt("date").Text="База от "+Data.Date;
  string state="";
  try{
   var progress=new Progress<int>(v=>{if(updatingCatalog)label.Text="Загрузка каталога · "+v+" / 256";});
   await Data.Update(progress);
   if(!win.IsVisible)return;
   Txt("date").Text="База от "+Data.Date;

   if(Data.UsingBackup)state="Открыта резервная база";
   CountPool();
   string stamp=Path.Combine(Path.GetDirectoryName(file),"last-extra.txt");
   if(!File.Exists(stamp)||(DateTime.UtcNow-File.GetLastWriteTimeUtc(stamp)).TotalHours>=24){
    label.Text="Пополняем каталог из VRClist…";

    try{
     await Data.Batch("","random",0);
     if(!win.IsVisible)return;
     await Data.Batch(String.Join(",",p.Categories.Select(i=>Data.Keys[i])),"random",0);
     Directory.CreateDirectory(Path.GetDirectoryName(file));
     File.WriteAllText(stamp,DateTime.UtcNow.ToString("o"));

    }catch{state+=(state.Length==0?"":" · ")+"VRClist недоступен";}
   }
   CatalogStatus(state);
  }catch{label.Text="Обновление недоступно · локальная база"; }
  finally{
   Txt("pool").ToolTip="Снимок VRChat World Search от "+Data.Date+" — "+Data.SnapshotTotal.ToString("N0")+" публичных миров. Счётчик учитывает фильтры доступности и дополнения VRClist.";
   updatingCatalog=false;B("more").IsEnabled=true;CountPool();
  }
 }
 void Status(){
  bool on=Running();Txt("status").Text=on?"●  VRChat запущен":"○  Запустите VRChat";
  B("roll").IsEnabled=on&&!busy&&ready;B("roll").Content=busy?"Ищем мир…":current==null?"Рандом":"Повторить рандом";
 }
 void Options(string group,string[] labels){
  var box=Find<Panel>(group);
  for(int j=0;j<labels.Length;j++){
   int i=j;var b=new Button{Content=labels[i],Margin=new Thickness(2),Padding=new Thickness(3,10,3,10),FontSize=13};
   b.Click+=(s,e)=>{p.Region=i;Sync();Save();};box.Children.Add(b);
  }
 }
 static string NumberText(long value){return value>0?value.ToString(CultureInfo.InvariantCulture):"";}
 void BindNumber(string name,Func<long> read,Action<long> write){
  var field=Find<TextBox>(name);
  bool editing=false;
  field.TextChanged+=(s,e)=>{
   if(updating||editing)return;
   long value=0;
   if(field.Text.Length>0&&!long.TryParse(field.Text,NumberStyles.None,CultureInfo.InvariantCulture,out value)){
    editing=true;field.Text=NumberText(read());field.CaretIndex=field.Text.Length;editing=false;return;
   }
   if(value!=read()){write(value);Save();}
  };
  field.LostFocus+=(s,e)=>field.Text=NumberText(read());
 }
 bool? CategoryState(int i){
  return p.ExcludedCategories.Contains(i)?(bool?)null:p.Categories.Contains(i);
 }
 void ToggleCategory(int i,bool exclude,CheckBox c){
  var selected=exclude?p.ExcludedCategories:p.Categories;
  bool remove=selected.Contains(i);
  p.Categories.Remove(i);p.ExcludedCategories.Remove(i);
  if(!remove)selected.Add(i);
  c.IsChecked=CategoryState(i);Save();
 }
 void Sync(){
  updating=true;
  Txt("region").Text=new[]{"EU","US West","US East","JP"}[p.Region]+"   /   Public";
  int i=0;foreach(Button b in Find<Panel>("regions").Children)StyleButton(b,i++==p.Region);
  int j=0;foreach(CheckBox c in Find<Panel>("cats").Children)c.IsChecked=CategoryState(j++);
  Find<TextBox>("min").Text=NumberText(p.Min);
  Find<TextBox>("maxSize").Text=NumberText(p.MaxSizeMb);
  Find<CheckBox>("unique").IsChecked=p.Unique;
  updating=false;
 }
 void CategoriesForRoll(World w){
  var box=Find<WrapPanel>("resultTags");box.Children.Clear();
  int mask=w.Mask>=0?w.Mask:Data.MakeMask(w.Tags??"");
  var categories=Enumerable.Range(0,Data.Names.Length).Where(i=>(mask&(1<<i))!=0).OrderByDescending(i=>p.Categories.Contains(i)).ToArray();
  box.Children.Add(new TextBlock{Text=categories.Length==0?"Категории мира не указаны":"Категории мира",Foreground=Brushes.Silver,Margin=new Thickness(0,4,10,4)});
  foreach(int i in categories){
   bool chosen=p.Categories.Contains(i);
   var label=new TextBlock{Text=(chosen?"✓  ":"")+Data.Names[i],Foreground=chosen?Brushes.Black:Brushes.White,FontSize=13};
   box.Children.Add(new Border{Background=chosen?Brushes.White:new SolidColorBrush(Color.FromRgb(43,43,49)),CornerRadius=new CornerRadius(7),Padding=new Thickness(9,4,9,4),Margin=new Thickness(0,0,6,4),Child=label,ToolTip=chosen?"Выбрано в фильтрах":"Категория мира"});
  }
  Txt("badge").Text=p.Categories.Count==0?"Без фильтра категорий":"По выбранным категориям";
 }
 bool descriptionExpanded;
 void FitDescription(){
  var label=Txt("description");
  if(label.ActualWidth<=0)return;
  var probe=new TextBlock{Text=label.Text,FontFamily=label.FontFamily,FontSize=label.FontSize,TextWrapping=TextWrapping.Wrap,LineHeight=20,LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
  probe.Measure(new Size(label.ActualWidth,double.PositiveInfinity));
  B("descriptionMore").Visibility=probe.DesiredSize.Height>40?Visibility.Visible:Visibility.Collapsed;
 }
 void ShowDescription(string value){
  descriptionExpanded=false;
  B("descriptionMore").Content="Читать полностью";
  B("descriptionMore").Visibility=Visibility.Collapsed;
  Txt("description").MaxHeight=40;
  Txt("description").Text=(value??"").Trim();
  Find<Border>("hero").Height=Txt("description").Text.Length==0?167:126;
  Find<StackPanel>("descriptionPanel").Visibility=Txt("description").Text.Length==0?Visibility.Collapsed:Visibility.Visible;
  FitDescription();
 }
 void Card(World w){
  current=w;Buttons();TranslateCard(w);
  Txt("title").Text=w.Name==w.Id?"Загружаем карточку…":w.Name;Txt("author").Text=w.Author;
  Txt("favorites").Text=w.Faves.HasValue?w.Faves.Value.ToString("N0"):"Нет данных";
  Txt("size").Text=w.Size.HasValue?w.Size.Value.ToString("0.#")+" МБ":"Нет данных";
  Find<Image>("cover").Source=null;
 }
 async void Picture(World w){
  try{
   if(w.Name==w.Id||String.IsNullOrWhiteSpace(w.Description)){
    await Data.Describe(w);
    if(current!=w)return;
    Card(w);if(w.Name==w.Id)Txt("title").Text=w.Id;else Save();
   }
   var bytes=await Data.Cover(w.Image);
   var bmp=Decode(bytes);
   if(current==w)Find<Image>("cover").Source=bmp;
  }catch{if(current==w)Txt("badge").Text="Обложка недоступна";}
 }
 static BitmapImage Decode(byte[] bytes){
  using(var ms=new MemoryStream(bytes)){var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.DecodePixelWidth=900;bmp.StreamSource=ms;bmp.EndInit();bmp.Freeze();return bmp;}
 }
 async Task Roll(){
  if(busy||!Running())return;
  busy=true;Note("");Status();for(int i=1;i<4;i++)B("tab"+i).IsEnabled=false;
  try{
   var found=await Data.Search(p,current,n=>Note("Ищем миры… Подборка "+n));
   CountPool();
   if(!win.IsVisible)return;
   var matches=found.Worlds;
   if(matches.Count==0){Note(found.Errors>0||Data.Paused?"Часть подборок недоступна. Попробуй позже.":"Миры не найдены. Проверено: "+found.Examined+". Нажми «Расширить базу» или измени фильтры.");return;}
   var w=matches[random.Next(matches.Count)];
   if(!Running()){Note("Запустите VRChat");return;}
   string url=w.Launch(Data.Regions[p.Region],random.Next(100000));
   try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
   catch{Note("Не удалось открыть ссылку vrchat://. Проверь установку VRChat.");return;}
   p.History.RemoveAll(x=>x.Id==w.Id);p.History.Insert(0,w);CategoriesForRoll(w);Card(w);
   Note("");Save();
   Picture(w);

  }catch(TaskCanceledException){Note("VRClist не ответил вовремя. Повтори попытку.");}
  catch(System.Net.Http.HttpRequestException){Note("Нет соединения с VRClist. Проверь интернет или попробуй позже.");}
  catch(Exception){Note("Не удалось прочитать каталог VRClist. Попробуй позже.");}
  finally{busy=false;Status();for(int i=1;i<4;i++)B("tab"+i).IsEnabled=true;}
 }
 void Init(){
  using(var x=Assembly.GetExecutingAssembly().GetManifestResourceStream("layout"))win=(Window)XamlReader.Load(x);
  win.MaxHeight=SystemParameters.WorkArea.Height;
  if(!testing&&File.Exists(file)){
   try{p=Data.Json().Deserialize<Prefs>(File.ReadAllText(file));}
   catch{p=Data.Json().Deserialize<Prefs>(File.ReadAllText(file+".bak"));}
  }
  InitLanguages();
  for(int j=0;j<4;j++){int i=j;B("tab"+j).Click+=(s,e)=>Tab(i);}
  for(int j=0;j<Data.Names.Length;j++){
   int i=j;var c=new CheckBox{Content=Data.Names[i],Style=(Style)win.FindResource("category")};
   c.Click+=(s,e)=>ToggleCategory(i,false,c);
   c.PreviewMouseRightButtonDown+=(s,e)=>{e.Handled=true;ToggleCategory(i,true,c);};
   Find<Panel>("cats").Children.Add(c);
  }

  Options("regions",new[]{"Европа","США · Запад","США · Восток","Япония"});
  BindNumber("min",()=>p.Min,v=>p.Min=v);
  BindNumber("maxSize",()=>p.MaxSizeMb,v=>p.MaxSizeMb=(int)v);
  Find<CheckBox>("unique").Click+=(s,e)=>{p.Unique=Find<CheckBox>("unique").IsChecked==true;Save();};
  B("reset").Click+=(s,e)=>{p.Min=0;p.MaxSizeMb=0;p.Categories.Clear();p.ExcludedCategories.Clear();p.Unique=true;Sync();Save();Note("Фильтры сброшены. Регион, история и чёрный список сохранены.");};
  B("ban").Click+=(s,e)=>{Block(current);Buttons();Note("Мир добавлен в чёрный список.");Save();};
  B("copy").Click+=(s,e)=>Copy(current);
  B("add").Click+=async(s,e)=>{
   var field=Find<TextBox>("manual");string id=Data.IdOf(field.Text);
   var match=System.Text.RegularExpressions.Regex.Match(field.Text.Trim(),@"^https://(?:www\.)?vrclist\.com/world/([0-9]{1,12})/?(?:[?#].*)?$");
   if(match.Success){
    B("add").IsEnabled=false;field.IsEnabled=false;Note("Получаем мир с VRClist…");
    try{
     var world=await Data.FromVrcList(match.Groups[1].Value);
     if(world==null){Note("Мир для ПК не найден.");return;}
     Block(world);field.Clear();Save();if(page==3){Rows();Note("Мир в чёрном списке.");}Buttons();
    }catch{Note("Не удалось загрузить мир. Проверь ссылку VRClist.");}
    finally{field.IsEnabled=true;B("add").IsEnabled=true;}
    return;
   }
   if(id==null){Note("Вставь ID мира или ссылку VRChat либо VRClist.");return;}
   Block(p.History.FirstOrDefault(x=>x.Id==id)??new World{Id=id,Name=id});field.Clear();Note("Мир в чёрном списке.");Rows();Buttons();Save();
  };
  B("clear").Click+=(s,e)=>{if(MessageBox.Show(win,"Очистить историю? Чёрный список сохранится.","VRC Random",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes){p.History.Clear();Rows();Save();}};
  Txt("description").SizeChanged+=(s,e)=>{if(e.WidthChanged)FitDescription();};
  B("descriptionMore").Click+=(s,e)=>{
   descriptionExpanded=!descriptionExpanded;
   Txt("description").MaxHeight=descriptionExpanded?double.PositiveInfinity:40;
   B("descriptionMore").Content=descriptionExpanded?"Свернуть":"Читать полностью";
  };
  B("roll").Click+=async(s,e)=>await Roll();
  Tab(0);Sync();Status();Buttons();
  win.Title="VRC Random "+ProgramUpdate.Current.ToString(3);
  Txt("installed").Text=ProgramUpdate.Current.ToString(3);
  if(!testing){
   win.Loaded+=async(sender,args)=>{await ProgramUpdate.Cleanup();CheckProgram();};
   B("updateApp").Click+=(sender,args)=>CheckProgram(true);
   versionTimer.Interval=TimeSpan.FromMinutes(15);versionTimer.Tick+=(sender,args)=>CheckProgram();versionTimer.Start();
  }
  if(!testing){B("more").Click+=(sender,args)=>Collect(20);win.Loaded+=(sender,args)=>Startup();poll.Interval=TimeSpan.FromSeconds(2);poll.Tick+=(s,e)=>Status();poll.Start();}
 }
 [STAThread] static void Main(string[] args){
  CultureInfo.CurrentCulture=new CultureInfo("ru-RU");
  System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
  var a=new VrcApp();
  #if CHECKS
  if(args.Length==1&&args[0]=="--release-test"){
   try{ProgramUpdate.Test();File.WriteAllText("release-test.txt","PASS version signature checksum replacement no-backup");}
   catch(Exception e){File.WriteAllText("release-test.txt",e.ToString());Environment.ExitCode=1;}
   return;
  }
  if(args.Length==1&&args[0]=="--update-test"){
   try{Data.TestUpdate().GetAwaiter().GetResult();}
   catch(Exception e){File.AppendAllText("update-test.txt",e.ToString());Environment.ExitCode=1;}
   return;
  }
  if(args.Length==1&&args[0]=="--live"){
   try{Data.Open().GetAwaiter().GetResult();var changed=Data.Update(new Progress<int>()).GetAwaiter().GetResult();File.WriteAllText("live.txt",Data.Date+" changed="+changed+" count="+Data.Count);}
   catch(Exception e){File.WriteAllText("live.txt",e.ToString());Environment.ExitCode=1;}
   return;
  }
  if(args.Length==1&&args[0]=="--catalog"){
   try{
    Data.Open().GetAwaiter().GetResult();
    var prefs=File.Exists(a.file)?Data.Json().Deserialize<Prefs>(File.ReadAllText(a.file)):new Prefs();
    var worlds=Data.Pool(new Prefs(),null).Worlds;
    var game=new Prefs{Min=10000,Categories=new List<int>{0}};
    var pool=Data.Pool(game,null);
    var all=new Prefs{Min=10000};
    var report=new List<string>{"total "+Data.SnapshotTotal+" pc "+Data.SnapshotPC+" embedded eligible "+Data.SnapshotEligible+" db "+worlds.Count,
    "games "+Data.Pool(new Prefs{Categories=new List<int>{0}},null).Worlds.Count+" games10k "+pool.Worlds.Count+" all10k "+Data.Pool(all,null).Worlds.Count+" current settings "+Data.Pool(prefs,null).Worlds.Count+" size "+worlds.Count(w=>w.Size.HasValue)+" known "+worlds.Count(w=>w.Faves.HasValue)};
    game.History=prefs.History;game.Blocked=prefs.Blocked;
    report.Add("games10k after exclusions "+Data.Pool(game,null).Worlds.Count);
    if(worlds.Count!=worlds.Select(w=>w.Id).Distinct().Count()||worlds.Count<190000||pool.Worlds.Any(w=>w.Faves==null||w.Faves<10000)||Data.DiskError)throw new Exception("invariant");
    foreach(var w in worlds.Where(w=>w.Row>=0&&w.Name==w.Id).OrderBy(w=>w.Row).Take(2)){
     Data.Describe(w).GetAwaiter().GetResult();report.Add("metadata "+(w.Name!=w.Id)+" preview "+(!String.IsNullOrEmpty(w.Image))+" favorites "+w.Faves);
    }
    var pick=new Random(41);
    var taken=new HashSet<string>();
    for(int i=0;i<100;i++){
     var w=pool.Worlds[pick.Next(pool.Worlds.Count)];
     if(!taken.Add(w.Id)||!w.Launch("eu",i).EndsWith("&attach=1"))throw new Exception("repeat");
     pool.Worlds.Remove(w);
    }
    report.Add("100 unique games OK");
    File.WriteAllLines("full.txt",report);
   }catch(Exception e){File.WriteAllText("full.txt",e.ToString());Environment.ExitCode=1;}
   return;
  }
  if(args.Length==1&&args[0]=="--test"){a.testing=true; a.Test();return;}
  if(args.Length==1&&(args[0]=="--expand"||args[0]=="--broad"||args[0]=="--readback")){
   try{
    var p=new Prefs{Min=10000,Categories=new List<int>{0}};
    Data.Open().GetAwaiter().GetResult();
    Action<string> log=t=>File.AppendAllText("coverage.txt",t+Environment.NewLine);
    log("Start: "+Data.Count+" games10k="+Data.Pool(p,null).Worlds.Count);
    if(args[0]=="--expand")Data.Expand(p,24,n=>log("Batch "+n+" count="+Data.Count+" games10k="+Data.Pool(p,null).Worlds.Count),()=>true).GetAwaiter().GetResult();
    if(args[0]=="--broad")Data.Expand(new Prefs(),24,n=>log("All "+n+" count="+Data.Count),()=>true).GetAwaiter().GetResult();
    var worlds=Data.Pool(new Prefs(),null).Worlds;
    var pool=Data.Pool(p,null);
    if(pool.Worlds.Any(w=>!w.Faves.HasValue||w.Faves<10000)||Data.DiskError||worlds.Select(w=>w.Id).Distinct().Count()!=worlds.Count)throw new Exception("invariant");
    log("Total "+worlds.Count+" known="+worlds.Count(w=>w.Faves.HasValue)+" games="+worlds.Count(w=>w.Tags.Contains("game"))+" games10k="+pool.Worlds.Count);
   }catch(Exception e){File.AppendAllText("coverage.txt",e.ToString());Environment.ExitCode=1;}
   return;
  }
#endif
  bool first;
  using(var mutex=new Mutex(true,"Local\\VRCRandomDesktop_1",out first)){
   if(!first && args.Length==1 && args[0]=="--after-update"){
    try{first=mutex.WaitOne(15000);}catch(AbandonedMutexException){first=true;}
   }
   if(!first){MessageBox.Show("VRC Random уже запущен. Закрой предыдущее окно и открой приложение снова.");return;}
   try{a.Init();new Application().Run(a.win);}catch(Exception ex){MessageBox.Show("Не удалось запустить VRC Random. "+ex.Message);}
  }
 }
#if CHECKS
 void Test(){
  try{
   Init();file=Path.GetFullPath("test-settings.json");
   Data.Open().GetAwaiter().GetResult();
   var gamesOnly=new Prefs{Categories=new List<int>{0}};
   var games=Data.Pool(gamesOnly,null).Worlds;
   gamesOnly.ExcludedCategories.Add(1);
   var filtered=Data.Pool(gamesOnly,null).Worlds;
   if(filtered.Count==0||filtered.Count>=games.Count||filtered.Any(x=>(x.Mask&3)!=1))throw new Exception("games without horror");
   File.WriteAllText("exclude-results.txt",games.Count+" games, "+filtered.Count+" after excluding horror");
   var list=Data.Parse(File.ReadAllText("search.json"));
   var w=list[0]; p.Categories.AddRange(new[]{1,8});
   if(list.Count==0||!list.All(p.Matches)||B("roll").IsEnabled||Data.IdOf(w.Url)!=w.Id)throw new Exception("selection");
   if(Data.IdOf("bad")!=null||Data.IdOf("https://vrchat.com/home/world/"+w.Id)!=w.Id)throw new Exception("URL");foreach(var reg in Data.Regions)if(!w.Launch(reg,89991).Contains("~region("+reg+")&attach=1"))throw new Exception("region");p.History.Add(w);if(p.Matches(w))throw new Exception("history");
   p.Unique=false;if(!p.Matches(w))throw new Exception("repeats");
   Block(w);if(p.Matches(w))throw new Exception("block");
   p.Blocked.Clear();p.Min=100;w.Faves=99;if(p.Matches(w))throw new Exception("minimum");
   w.Faves=null;if(p.Matches(w))throw new Exception("null threshold");w.Faves=100;p.MaxSizeMb=50;w.Size=50.1;if(p.Matches(w))throw new Exception("limit");
   w.Size=null;if(!p.Matches(w))throw new Exception("unknown");
   if(Data.Json().Deserialize<Prefs>("{\"Limit\":4}").MaxSizeMb!=300)throw new Exception("old settings");
   Sync();
   var size=Find<TextBox>("maxSize");var fav=Find<TextBox>("min");
   size.Text="137";w.Size=137;if(!p.Matches(w))throw new Exception("inclusive");
   w.Size=137.01;if(p.Matches(w))throw new Exception("max");
   size.Clear();w.Faves=99;if(p.Matches(w))throw new Exception("min stays");
   fav.Clear();if(!p.Matches(w))throw new Exception("empty");
   p=Data.Json().Deserialize<Prefs>(File.ReadAllText(file));Sync();
   if(size.Text!=""||fav.Text!=""||p.Min!=0||p.MaxSizeMb!=0)throw new Exception("empty persistence");
   size.Text="137";fav.Text="100";w.Faves=100;
   p=Data.Json().Deserialize<Prefs>(File.ReadAllText(file));if(p.MaxSizeMb!=137)throw new Exception("custom size");
   if(p.History.Count!=1||p.Min!=100||!w.Launch("eu",23).EndsWith(":00023~region(eu)&attach=1"))throw new Exception("persistence/link");
   CategoriesForRoll(new World{Mask=511});
   var chips=Find<WrapPanel>("resultTags");
   if(chips.Children.Count!=10||!((TextBlock)((Border)chips.Children[1]).Child).Text.StartsWith("✓"))throw new Exception("all tags");
   CategoriesForRoll(new World{Mask=0});
   if(chips.Children.Count!=1)throw new Exception("stale tags");
   Sync();CategoriesForRoll(w);Card(w);
   if(Find<StackPanel>("descriptionPanel").Visibility!=Visibility.Collapsed)throw new Exception("empty description");
   w.Description="Первая строка\nВторая строка\nТретья строка";
   Card(w);
   var host=(FrameworkElement)win.Content;
   host.Measure(new Size(650,750));host.Arrange(new Rect(0,0,650,750));host.UpdateLayout();
   if(B("descriptionMore").Visibility!=Visibility.Visible)throw new Exception("long description button");
   B("descriptionMore").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(!double.IsPositiveInfinity(Txt("description").MaxHeight))throw new Exception("expand");
   w.Description="Осмотри комнату, найди спрятанные подсказки и попробуй открыть дверь.";
   Card(w);
   B("en").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(Data.Json().Deserialize<Prefs>(File.ReadAllText(file)).Language!="en")throw new Exception("language persistence");
   B("original").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(p.Language!="original"||Txt("description").Text!=w.Description)throw new Exception("original");
   B("ru").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(Txt("description").Text!=w.Description||Txt("description").MaxHeight!=40)throw new Exception("description reset");
   if(Txt("installed").Text!=ProgramUpdate.Current.ToString(3)||B("updateApp")==B("more"))throw new Exception("version UI");
   ShowVersion(new Version(1,11,0,0));
   if(B("updateApp").Background!=Brushes.White || B("updateApp").Foreground!=Brushes.Black)throw new Exception("highlight");
   ShowVersion(ProgramUpdate.Current);
   Note("");CatalogStatus("");ReleaseStatus("");
   foreach(var key in new[]{"notice","sync","release"})if(Txt(key).Visibility!=Visibility.Collapsed)throw new Exception(key);
   if(B("updateApp").Background.ToString()!=B("more").Background.ToString())throw new Exception("default color");
   if(chips.Children.Count<3)throw new Exception("matched tags");
   var cat=(CheckBox)Find<Panel>("cats").Children[1];
   Action left=()=>cat.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
   Action right=()=>cat.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Right){RoutedEvent=UIElement.PreviewMouseRightButtonDownEvent});
   right();
   if(cat.IsChecked!=null||p.Categories.Contains(1)||!p.ExcludedCategories.Contains(1))throw new Exception("right click");
   p=Data.Json().Deserialize<Prefs>(File.ReadAllText(file));Sync();
   if(cat.IsChecked!=null||p.Filter(w))throw new Exception("saved exclusion");
   right();if(cat.IsChecked!=false||p.ExcludedCategories.Contains(1))throw new Exception("clear right");
   left();left();if(cat.IsChecked!=false||p.Categories.Contains(1))throw new Exception("clear left");
   right();
   var check=new Prefs{ExcludedCategories=new List<int>{1,5}};
   if(check.Filter(new World{Mask=3})||check.Filter(new World{Mask=32})||!check.Filter(new World{Mask=1}))throw new Exception("exclude any");
   check.Categories.Add(0);
   if(check.Filter(new World{Mask=3})||check.Filter(new World{Mask=4})||!check.Filter(new World{Mask=1}))throw new Exception("combined");
   left();
   if(cat.IsChecked!=true||p.ExcludedCategories.Contains(1))throw new Exception("include conflict");
   right();Block(w);B("reset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(p.ExcludedCategories.Count!=0||p.Categories.Count!=0||p.Blocked.Count!=1||p.History.Count!=1)throw new Exception("reset");
   p.Categories.Add(0);p.ExcludedCategories.Add(1);p.ExcludedCategories.Add(5);Sync();
   for(int i=0;i<4;i++){
    Tab(i);var root=(FrameworkElement)win.Content;root.Measure(new Size(650,750));root.Arrange(new Rect(0,0,650,750));root.UpdateLayout();
    var bmp=new RenderTargetBitmap(650,750,96,96,PixelFormats.Pbgra32);bmp.Render(root);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create("test"+i+".png"))png.Save(fs);
   }
   File.WriteAllText("test.txt","PASS "+list.Count);
  }catch(Exception e){File.WriteAllText("test.txt",e.ToString());Environment.ExitCode=1;}
 }
#endif
}































