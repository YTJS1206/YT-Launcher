using System.Diagnostics;
using YTLauncher.Core.Services;

// 用法：
//   dotnet run                 拉最新正式版并打印解析结果
//   dotnet run 1.20.1          指定版本
//   dotnet run selftest        跑本地逻辑自检（不联网）
//   dotnet run java 21         下载并检测一个 JRE（验证自动下载链路）

if (args.Length > 0 && args[0] == "version")
{
    Console.WriteLine($"VersionInfo：{YTLauncher.Core.VersionInfo.Version}");
    var versionOpts = new LaunchOptions();
    Console.WriteLine($"LaunchOptions.LauncherVersion：{versionOpts.LauncherVersion}");
    return;
}

if (args.Length > 0 && args[0] == "selftest")
{
    RunSelfTest();
    return;
}

if (args.Length > 1 && args[0] == "java")
{
    var major = int.Parse(args[1]);
    using var installer = new JavaInstaller("/tmp/ytlauncher-runtime");
    Console.WriteLine($"正在准备 Java {major}…");

    var progress = new Progress<JavaDownloadProgress>(p =>
        Console.Write($"\r下载 {p.Bytes / 1024 / 1024} MB" + (p.Total > 0 ? $" / {p.Total / 1024 / 1024} MB" : "")));

    var java = await installer.EnsureAsync(major, progress);
    Console.WriteLine();
    Console.WriteLine($"就绪：{java.Path}，主版本 {java.MajorVersion}，厂商 {java.Vendor ?? "未知"}");
    return;
}

if (args.Length > 1 && args[0] == "install")
{
    var id = args[1];
    using var h = new HttpClient();
    using var mc = new ManifestClient(h);
    var mf = await mc.GetManifestAsync();
    var e = mf.Versions.First(v => v.Id == id);

    var root = $"/tmp/yt-install-{id}";
    var ins = new VersionInstaller(root, new FileDownloader(h), mc);

    var sw = Stopwatch.StartNew();
    var progress = new Progress<InstallProgress>(p =>
    {
        if (p.Total > 0) Console.Write($"\r{p.Phase} {p.Done}/{p.Total}");
    });

    var ver = await ins.InstallAsync(e, progress);
    sw.Stop();

    Console.WriteLine($"\n用时 {sw.Elapsed.TotalSeconds:0}s");
    Console.WriteLine($"客户端 jar：{new FileInfo(ins.ClientJarPath(id)).Length / 1024 / 1024} MB");
    Console.WriteLine($"natives：{Directory.GetFiles(ins.NativesDir(id), "*", SearchOption.AllDirectories).Length} 个文件");

    var virtualDir = ins.VirtualAssetsDir(ver.AssetIndex!.Id);
    Console.WriteLine($"virtual 资源：{(Directory.Exists(virtualDir) ? Directory.GetFiles(virtualDir, "*", SearchOption.AllDirectories).Length : 0)} 个");

    var gameDir = Path.Combine(root, "game");
    Directory.CreateDirectory(gameDir);
    ins.PrepareLegacyAssets(ver, gameDir);

    var resDir = Path.Combine(gameDir, "resources");
    Console.WriteLine($"resources：{(Directory.Exists(resDir) ? Directory.GetFiles(resDir, "*", SearchOption.AllDirectories).Length : 0)} 个");
    Console.WriteLine($"game_assets：{ins.GetGameAssetsDir(ver, gameDir)}");

    var l = new MinecraftLauncher(ins);
    var o = l.CreateOptions(ver, new AuthResult("Dev", "0123456789abcdef0123456789abcdef", "tok"),
        new JavaInfo("java", 8), gameDir);
    var launchArgs = ArgumentBuilder.Build(ver, o);
    Console.WriteLine("参数：" + string.Join(" ", launchArgs.Skip(1).Take(16)));
    return;
}

if (args.Length > 2 && args[0] == "verify")
{
    var root = args[1];
    var id = args[2];

    using var hc6 = new HttpClient();
    using var mc6 = new ManifestClient(hc6);
    var ins6 = new VersionInstaller(root, new FileDownloader(hc6), mc6);

    var v6 = ins6.LoadMerged(id)!;
    var verifier = new FileVerifier(ins6);
    var res = verifier.Verify(v6);

    Console.WriteLine($"检查 {res.Checked} 项：缺失 {res.Missing.Count}，损坏 {res.Corrupt.Count}");
    foreach (var x in res.Missing.Take(3)) Console.WriteLine("  缺失：" + x);
    foreach (var x in res.Corrupt.Take(3)) Console.WriteLine("  损坏：" + x);
    return;
}

if (args.Length > 2 && args[0] == "runforge")
{
    var root = args[1];
    var id = args[2];
    var javaPath = args.Length > 3
        ? args[3]
        : "/tmp/ytlauncher-runtime/jre-21/jdk-21.0.13.1+2-jre/bin/java";

    using var hc5 = new HttpClient();
    using var mc5 = new ManifestClient(hc5);
    var ins5 = new VersionInstaller(root, new FileDownloader(hc5), mc5);

    var child = ManifestClient.ReadLocal(ins5.VersionJsonPath(id));
    var mf5 = await mc5.GetManifestAsync();
    var pe = mf5.Versions.First(v => v.Id == child.InheritsFrom);
    var (parent5, _) = await mc5.GetVersionWithJsonAsync(pe.Url);
    var merged5 = VersionMerger.Merge(child, parent5);

    var gameDir = Path.Combine(root, "instances", id);
    Directory.CreateDirectory(gameDir);

    var l5 = new MinecraftLauncher(ins5);
    var o5 = l5.CreateOptions(merged5, new AuthResult("Dev", "0123456789abcdef0123456789abcdef", "tok"),
        new JavaInfo(javaPath, 21), gameDir);
    var a5 = ArgumentBuilder.Build(merged5, o5);

    Console.WriteLine($"启动 {a5.Count} 个参数，工作目录 {gameDir}");
    var lines = 0;
    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
    var code = await ProcessRunner.RunAsync(javaPath, a5, gameDir, line =>
    {
        if (lines++ < 25) Console.WriteLine("  | " + line);
    }, cts.Token);

    Console.WriteLine($"退出码：{code}（90 秒超时算正常，说明进到游戏循环了）");
    return;
}

if (args.Length > 2 && args[0] == "forgecheck")
{
    var root = args[1];
    var id = args[2];

    using var hc4 = new HttpClient();
    using var mc4 = new ManifestClient(hc4);

    var ins4 = new VersionInstaller(root, new FileDownloader(hc4), mc4);
    var child = ManifestClient.ReadLocal(ins4.VersionJsonPath(id));
    Console.WriteLine($"Forge 版本：{child.Id}，inheritsFrom={child.InheritsFrom}，mainClass={child.MainClass}");

    var mf4 = await mc4.GetManifestAsync();
    var parentEntry = mf4.Versions.First(v => v.Id == child.InheritsFrom);
    var (parent, _) = await mc4.GetVersionWithJsonAsync(parentEntry.Url);

    var merged = VersionMerger.Merge(child, parent);
    var l = new MinecraftLauncher(ins4);
    var cpItems = l.BuildClassPath(merged).Split(Path.PathSeparator);

    Console.WriteLine($"合并库：{merged.Libraries.Count}，classpath {cpItems.Length} 项");

    // 把缺失的父版本库和客户端 jar 补齐（真实流程里这是 InstallAsync 做的）
    var missing = merged.Libraries
        .Select(lib => ins4.ResolveLibrary(lib))
        .Where(f => f is not null && !File.Exists(f.Path))
        .ToList();

    Console.WriteLine($"缺失文件：{missing.Count} 个，开始补齐…");

    using (var dl2 = new FileDownloader(hc4))
    {
        var done = 0;
        foreach (var file in missing)
        {
            if (file!.Url is null) continue;
            await dl2.DownloadAsync(file.Url, file.Path, file.Sha1);
            done++;
            if (done % 10 == 0) Console.WriteLine($"  已补 {done}/{missing.Count}");
        }
    }

    var clientJar = ins4.ClientJarPath(merged.ClientVersionId ?? merged.Id);
    if (!File.Exists(clientJar) && merged.Downloads?.Client is { Url: not null } client)
    {
        using var dl3 = new FileDownloader(hc4);
        await dl3.DownloadAsync(client.Url, clientJar, client.Sha1);
        Console.WriteLine("客户端 jar 已补齐");
    }

    cpItems = l.BuildClassPath(merged).Split(Path.PathSeparator);
    Console.WriteLine($"补齐后缺失文件：{cpItems.Count(x => !File.Exists(x))} 个");
    Console.WriteLine($"主类：{merged.MainClass}");

    var fopts = l.CreateOptions(merged, new AuthResult("Dev", "0123456789abcdef0123456789abcdef", "tok"),
        new JavaInfo("java", 17), Path.Combine(root, "instances", id));
    var fargs = ArgumentBuilder.Build(merged, fopts);
    Console.WriteLine($"参数 {fargs.Count} 项，含 --launchTarget：{fargs.Any(a => a.Contains("launchTarget"))}");
    Console.WriteLine("样例：" + string.Join(" ", fargs.Where(a => a.StartsWith("--") || a.Contains("forge")).Take(6)));
    return;
}

if (args.Length > 0 && args[0] == "mrpack")
{
    var root = "/tmp/yt-mrpack";
    if (Directory.Exists(root)) Directory.Delete(root, true);

    var modrinth = new ModrinthService();
    var (hits, _) = await modrinth.SearchAsync("sodium", "1.20.1", "fabric", "mod", 1);
    if (hits.Count == 0) { Console.WriteLine("搜索失败"); return; }

    var versions = await modrinth.GetVersionsAsync(hits[0].Id, "1.20.1", "fabric");
    var picked = versions.FirstOrDefault(v => v.VersionType == "release") ?? versions[0];
    var file = picked.Files[0];

    var modsDir = Path.Combine(root, "instances", "demo", "mods");
    Directory.CreateDirectory(modsDir);
    File.WriteAllText(Path.Combine(modsDir, file.SafeFileName), "fake");

    Directory.CreateDirectory(Path.Combine(root, "instances", "demo", "config"));
    File.WriteAllText(Path.Combine(root, "instances", "demo", "config", "a.txt"), "cfg");

    new ModIndex(modsDir).Record(file.SafeFileName, new ModRef("modrinth", hits[0].Id, picked.Id));

    var detail = new YTLauncher.Core.Models.VersionDetail
    {
        Id = "fabric-loader-0.16.9-1.20.1",
        Loader = "fabric",
        ClientVersionId = "1.20.1"
    };

    var check = new ModIndex(modsDir).Load();
    Console.WriteLine($"索引条数：{check.Count}，包含 {file.SafeFileName}：{check.ContainsKey(file.SafeFileName)}");
    var fetched = await modrinth.GetVersionAsync(picked.Id);
    Console.WriteLine($"按 id 取版本：{(fetched is null ? "null" : fetched.Files.Count + " 个文件")}");
    if (fetched is not null)
        Console.WriteLine($"文件名匹配：{fetched.Files.Any(f => f.FileName == file.SafeFileName || f.SafeFileName == file.SafeFileName)}，sha1：{fetched.Files[0].Sha1 is not null}");

    var outPath = Path.Combine(root, "demo.mrpack");
    await MrpackExporter.ExportAsync(root, "demo", outPath, detail, modrinth);

    using var zip = System.IO.Compression.ZipFile.OpenRead(outPath);
    foreach (var e in zip.Entries) Console.WriteLine("  " + e.FullName);

    var indexEntry = zip.GetEntry("modrinth.index.json")!;
    using var reader = new StreamReader(indexEntry.Open());
    var json = await reader.ReadToEndAsync();
    Console.WriteLine("  含 sha1：" + json.Contains("sha1"));
    Console.WriteLine("  含 sha512：" + json.Contains("sha512"));
    Console.WriteLine("  fabric-loader 依赖：" + json.Contains("fabric-loader"));
    Console.WriteLine("  下载地址：" + json.Contains("cdn.modrinth.com"));
    return;
}

if (args.Length > 0 && args[0] == "lan")
{
    var seconds = args.Length > 1 ? int.Parse(args[1]) : 5;
    Console.WriteLine($"扫描 {seconds} 秒…");
    var worlds = await LanScanner.ScanAsync(TimeSpan.FromSeconds(seconds));
    foreach (var w in worlds) Console.WriteLine($"发现：{w.Motd} @ {w.Address}");
    Console.WriteLine($"共 {worlds.Count} 个");
    return;
}

if (args.Length > 0 && args[0] == "optifine")
{
    var root = "/tmp/yt-of-root";
    var mc = "1.20.1";

    Directory.CreateDirectory(Path.Combine(root, "versions", mc));
    if (!File.Exists(Path.Combine(root, "versions", mc, mc + ".jar")))
        File.Copy("/tmp/client-1.20.1.jar", Path.Combine(root, "versions", mc, mc + ".jar"), true);
    if (!File.Exists(Path.Combine(root, "versions", mc, mc + ".json")))
        File.Copy("/tmp/v.json", Path.Combine(root, "versions", mc, mc + ".json"), true);

    var installer = new VersionInstaller(root, new FileDownloader(), new ManifestClient());
    var service = new OptiFineService(installer);
    var id = await service.InstallAsync(mc, "/tmp/jre17/bin/java",
        new Progress<InstallProgress>(p2 => Console.WriteLine("  " + p2.Message)));

    Console.WriteLine($"生成版本：{id}");
    var dir = Path.Combine(root, "versions", id);
    Console.WriteLine($"json 存在：{File.Exists(Path.Combine(dir, id + ".json"))}，jar 存在：{File.Exists(Path.Combine(dir, id + ".jar"))}");

    using var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(dir, id + ".jar"));
    Console.WriteLine($"补丁后包含 optifine 类：{zip.Entries.Any(e => e.FullName.StartsWith("optifine/"))}");

    var merged = installer.LoadMerged(id);
    Console.WriteLine($"合并后 mainClass：{merged.MainClass}");
    Console.WriteLine($"库数量：{merged.Libraries.Count}，含 launchwrapper：{merged.Libraries.Any(l => l.Name.Contains("launchwrapper"))}");
    var raw = File.ReadAllText(Path.Combine(dir, id + ".json"));
    Console.WriteLine($"配置含 OptiFineTweaker：{raw.Contains("optifine.OptiFineTweaker")}");
    return;
}

if (args.Length > 0 && args[0] == "world")
{
    var modsDir = "/tmp/yt-world-test/mods";
    Directory.CreateDirectory(modsDir);
    Directory.CreateDirectory("/tmp/yt-world-test");

    var index = new ModIndex(modsDir);
    index.Record("sodium.jar", new ModRef("modrinth", "AANobbMI", "v1"));
    index.Record("sodium-extra.jar", new ModRef("modrinth", "P7dR8mSH", "v2"));
    Console.WriteLine($"索引回读：{index.Load().Count} 条，AANobbMI 的文件 = {string.Join(",", index.FilesOfProject("AANobbMI"))}");
    index.Forget("sodium.jar");
    Console.WriteLine($"删除后：{index.Load().Count} 条");

    // 世界 zip
    var worldZip = "/tmp/yt-world-test/world.zip";
    using (var zip = System.IO.Compression.ZipFile.Open(worldZip, System.IO.Compression.ZipArchiveMode.Create))
    {
        var e = zip.CreateEntry("level.dat");
        using var w = new StreamWriter(e.Open());
        w.Write("fake");
    }

    var savesDir = "/tmp/yt-world-test/saves";
    var folder = WorldInstaller.Install(worldZip, savesDir);
    Console.WriteLine($"世界安装：{folder}，level.dat 存在={File.Exists(Path.Combine(savesDir, folder, "level.dat"))}");
    return;
}

if (args.Length > 0 && args[0] == "roundtrip")
{
    var rootA = "/tmp/yt-export-a";
    var rootB = "/tmp/yt-export-b";
    if (Directory.Exists(rootA)) Directory.Delete(rootA, true);
    if (Directory.Exists(rootB)) Directory.Delete(rootB, true);

    var inst = Path.Combine(rootA, "instances", "demo");
    Directory.CreateDirectory(Path.Combine(inst, "mods"));
    Directory.CreateDirectory(Path.Combine(inst, "saves", "world1"));
    File.WriteAllText(Path.Combine(inst, "mods", "a.jar"), "jar");
    File.WriteAllText(Path.Combine(inst, "saves", "world1", "level.dat"), "nbt");
    Directory.CreateDirectory(Path.Combine(rootA, "versions", "demo"));
    File.WriteAllText(Path.Combine(rootA, "versions", "demo", "demo.json"), "{}");

    var zip = InstanceExporter.Export(rootA, "demo", "/tmp/yt-exports");
    Console.WriteLine($"导出：{Path.GetFileName(zip)}（{new FileInfo(zip).Length} 字节）");

    var imported = InstanceImporter.Import(zip, rootB);
    Console.WriteLine($"导入：{imported.Id}，{imported.Files} 个文件");

    var restored = Path.Combine(rootB, "instances", "demo", "mods", "a.jar");
    var versionJson = Path.Combine(rootB, "versions", "demo", "demo.json");
    Console.WriteLine($"内容还原：{File.Exists(restored)}，版本 json：{File.Exists(versionJson)}");
    return;
}

if (args.Length > 1 && args[0] == "skin")
{
    var svc = new SkinService();
    var url = await svc.GetSkinUrlAsync(args[1]);
    Console.WriteLine(url is null ? "没有拿到皮肤地址" : "皮肤地址：" + url);
    return;
}

if (args.Length > 1 && args[0] == "saveinfo")
{
    var info = NbtReader.ReadSaveInfo(args[1]);
    Console.WriteLine(info is null
        ? "读不出来"
        : $"存档名={info.LevelName} 版本={info.Version} 最后游玩={info.LastPlayed:yyyy-MM-dd HH:mm} 极限={info.Hardcore}");
    return;
}

if (args.Length > 1 && args[0] == "nbt")
{
    Console.WriteLine(NbtReader.Describe(args[1]));
    return;
}

if (args.Length > 1 && args[0] == "srv")
{
    foreach (var host in args[1..])
    {
        var srv = await DnsSrvResolver.ResolveAsync(host);
        Console.WriteLine(srv is null
            ? $"{host} → 没有 SRV 记录"
            : $"{host} → {srv.Target}:{srv.Port}（priority {srv.Priority}）");

        var (h, p2) = await ServerPinger.ResolveEndpointAsync(host);
        Console.WriteLine($"   实际连接：{h}:{p2}");
    }
    return;
}

if (args.Length > 1 && args[0] == "ping")
{
    var store = new ServerStore("/tmp/yt-server-test");
    store.Save(new[] { new SavedServer { Name = "hypixel", Address = "mc.hypixel.net" } });
    Console.WriteLine($"服务器列表回读：{string.Join(",", store.Load().Select(x => x.Address))}");

    foreach (var addr in args[1..])
    {
        var st = await ServerPinger.PingAsync(addr);
        Console.WriteLine(st.Online
            ? $"{addr} → 在线 {st.LatencyMs}ms | {st.OnlinePlayers}/{st.MaxPlayers} | {st.Version} | {st.Motd}"
            : $"{addr} → 离线：{st.Error}");
    }
    return;
}

if (args.Length > 0 && args[0] == "instances")
{
    var root = "/tmp/yt-instance-test";
    if (Directory.Exists(root)) Directory.Delete(root, true);

    var svc = new InstanceService(root);
    svc.EnsureLayout("demo-instance");

    File.WriteAllText(Path.Combine(svc.InstancesDir, "demo-instance", "mods", "a.jar"), "x");
    File.WriteAllText(Path.Combine(svc.InstancesDir, "demo-instance", "resourcepacks", "pack.zip"), "x");
    Directory.CreateDirectory(Path.Combine(svc.InstancesDir, "demo-instance", "saves", "world1"));

    svc.Save("demo-instance", new InstanceSettings(8192, 1920, 1080, true, "-XX:+UseG1GC", ""));
    var loaded = svc.Load("demo-instance");
    Console.WriteLine($"设置回读：内存={loaded.MaxMemoryMb} 窗口={loaded.WindowWidth}x{loaded.WindowHeight} 全屏={loaded.Fullscreen} jvm={loaded.JvmArgs}");

    var list = svc.List();
    foreach (var i in list)
        Console.WriteLine($"实例 {i.Id}: 模组={i.Mods} 资源包={i.ResourcePacks} 光影={i.ShaderPacks} 存档={i.Saves}");

    // 资源包启停
    var packDir = Path.Combine(svc.DirOf("demo-instance"), "resourcepacks");
    var packs = PackManager.Scan(packDir);
    Console.WriteLine($"资源包：{packs[0].FileName} 启用={packs[0].Enabled}");
    var moved = PackManager.Toggle(packs[0].Path);
    Console.WriteLine($"禁用后：{Path.GetFileName(moved)} → 重新扫描启用={PackManager.Scan(packDir)[0].Enabled}");
    PackManager.Toggle(moved);

    // 存档备份
    var saveDir = Path.Combine(svc.DirOf("demo-instance"), "saves", "world1");
    File.WriteAllText(Path.Combine(saveDir, "level.dat"), "fake-nbt");
    var saves = SaveManager.Scan(Path.Combine(svc.DirOf("demo-instance"), "saves"));
    var zip = SaveManager.Backup(saves[0].Path, Path.Combine(svc.DirOf("demo-instance"), "backups"));
    using (var z = System.IO.Compression.ZipFile.OpenRead(zip))
        Console.WriteLine($"备份：{Path.GetFileName(zip)}，{new FileInfo(zip).Length} 字节，条目 {z.Entries.Count}");

    // 备份列表 + 恢复
    var backups = BackupArchive.List(Path.Combine(svc.DirOf("demo-instance"), "backups"));
    Console.WriteLine($"备份列表：{backups.Count} 个，最新 {backups[0].FileName}");
    var restored = BackupArchive.Restore(backups[0].Path, Path.Combine(svc.DirOf("demo-instance"), "saves"));
    Console.WriteLine($"恢复结果：{restored}，存在={Directory.Exists(Path.Combine(svc.DirOf("demo-instance"), "saves", restored))}");

    // 实例导出
    var exported = InstanceExporter.Export(svc.DirOf("demo-instance"),
        Path.Combine(svc.DirOf("demo-instance"), "..", "exports"), "demo-instance");
    using (var z2 = System.IO.Compression.ZipFile.OpenRead(exported))
        Console.WriteLine($"导出：{Path.GetFileName(exported)}，条目 {z2.Entries.Count}（{new FileInfo(exported).Length} 字节）");
    return;
}

if (args.Length > 0 && args[0] == "packtest")
{
    var svc = new ModrinthService();

    var (rp, rpTotal) = await svc.SearchAsync("faithful", "1.20.1", null, "resourcepack", 3);
    Console.WriteLine($"资源包命中 {rpTotal}：{string.Join(" / ", rp.Select(x => x.Title))}");

    var (sh, shTotal) = await svc.SearchAsync("complementary", "1.20.1", null, "shader", 3);
    Console.WriteLine($"光影命中 {shTotal}：{string.Join(" / ", sh.Select(x => x.Title))}");

    var versions = await svc.GetVersionsAsync("fabulously-optimized", null, null);
    var mr = versions.SelectMany(v => v.Files).FirstOrDefault(f => f.FileName.EndsWith(".mrpack"));
    if (mr is null) { Console.WriteLine("没找到 .mrpack"); return; }

    var path = "/tmp/test-pack.mrpack";
    using var dl = new FileDownloader();
    await dl.DownloadAsync(mr.Url, path, mr.Sha1);
    Console.WriteLine($"下载 {mr.FileName}：{new FileInfo(path).Length / 1024} KB");

    var info = ModpackParser.TryParseMrpack(path);

    var extractDir = "/tmp/yt-pack-extract";
    if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true);
    Directory.CreateDirectory(extractDir);
    var extracted = ModpackExtractor.ExtractOverrides(path, extractDir);
    Console.WriteLine($"覆盖文件解压：{extracted} 个；样例存在={File.Exists(Path.Combine(extractDir, "config", "modpack_defaults", "config", "dynamic_fps.json"))}");
    Console.WriteLine(info is null
        ? "解析失败"
        : $"包名={info.Name} 版本={info.VersionId} 游戏={info.GameVersion} 依赖={string.Join(",", info.Dependencies.Select(d => d.Key + "=" + d.Value))} 文件={info.Files.Count}");
    return;
}

if (args.Length > 0 && args[0] == "modrinth")
{
    var svc = new ModrinthService();
    var (hits, total) = await svc.SearchAsync("sodium", "1.20.1", "fabric", "mod", 3);
    Console.WriteLine($"搜索命中 {total} 个：");
    foreach (var h in hits) Console.WriteLine($"  {h.Title} · {h.Author} · {h.Downloads}");

    var first = hits[0];
    var versions = await svc.GetVersionsAsync(first.Id, "1.20.1", "fabric");
    Console.WriteLine($"{first.Title} 版本数：{versions.Count}，最新 {versions[0].VersionNumber}");

    var file = versions[0].Files[0];
    var dir = "/tmp/yt-modrinth";
    Directory.CreateDirectory(dir);
    var dest = Path.Combine(dir, file.FileName);

    using var dl = new FileDownloader();
    await dl.DownloadAsync(file.Url, dest, file.Sha1);
    var ok = file.Sha1 is null || FileDownloader.FileMatches(dest, file.Sha1);
    Console.WriteLine($"下载 {file.FileName}：{new FileInfo(dest).Length / 1024} KB，SHA1 {(ok ? "匹配" : "不匹配")}，依赖 {versions[0].Dependencies.Count} 个");
    return;
}

if (args.Length > 0 && args[0] == "mods")
{
    var dir = "/tmp/yt-mods";
    if (Directory.Exists(dir)) Directory.Delete(dir, true);
    Directory.CreateDirectory(dir);

    // 造三个假模组：Fabric / Quilt / Forge
    void MakeJar(string file, string entry, string content)
    {
        using var zip = System.IO.Compression.ZipFile.Open(
            Path.Combine(dir, file), System.IO.Compression.ZipArchiveMode.Create);
        var e = zip.CreateEntry(entry);
        using var w = new StreamWriter(e.Open());
        w.Write(content);
    }

    MakeJar("sodium.jar", "fabric.mod.json",
        "{\"id\":\"sodium\",\"name\":\"Sodium\",\"version\":\"0.5.8\",\"description\":\"渲染优化\"}");
    MakeJar("quilted.jar", "quilt.mod.json",
        "{\"quilt_loader\":{\"id\":\"qmod\",\"version\":\"1.2.3\",\"metadata\":{\"name\":\"Quilted Thing\"}}}");
    MakeJar("jei.jar", "META-INF/mods.toml",
        "modLoader=\"javafml\"\n[[mods]]\nmodId=\"jei\"\ndisplayName=\"Just Enough Items\"\nversion=\"15.2.0\"");

    var mods = ModScanner.Scan(dir);
    foreach (var mod in mods)
        Console.WriteLine($"{mod.Loader,-9} {mod.Name,-22} {mod.Version,-10} id={mod.Id}");

    // 启停
    var first = mods[0];
    var newPath = ModManager.Toggle(first.FilePath);
    Console.WriteLine($"禁用后：{Path.GetFileName(newPath)}");
    var after = ModScanner.Scan(dir).First(x => x.Id == first.Id);
    Console.WriteLine($"重新扫描 Enabled={after.Enabled}");

    var back = ModManager.Toggle(after.FilePath);
    Console.WriteLine($"重新启用：{Path.GetFileName(back)}");
    return;
}

if (args.Length > 0 && args[0] == "neoforge")
{
    var svc = new NeoForgeService();
    foreach (var mc in new[] { "1.20.4", "1.21.1", "26.3" })
    {
        var b = await svc.GetBuildAsync(mc);
        Console.WriteLine($"{mc} → {(b?.NeoVersion ?? "无")}{(b is null ? "" : " | " + b.InstallerUrl)}");
    }
    return;
}

if (args.Length > 1 && args[0] == "forge")
{
    var game = args.Length > 2 ? args[2] : "1.20.1";
    var javaPath = args.Length > 3 ? args[3] : "/tmp/ytlauncher-runtime/jre-21/jdk-21.0.13.1+2-jre/bin/java";

    using var hc3 = new HttpClient();
    var build = await new ForgeService(hc3).GetBuildAsync(game);
    Console.WriteLine($"Forge：{build?.ForgeVersion}，id={build?.Id}");
    Console.WriteLine($"installer：{build?.InstallerUrl}");

    var path = "/tmp/forge-installer.jar";
    using var dl = new FileDownloader(hc3);
    await dl.DownloadAsync(build!.InstallerUrl, path, null);
    Console.WriteLine($"已下载：{new FileInfo(path).Length / 1024} KB");

    if (File.Exists(javaPath))
    {
        var code = await ProcessRunner.RunAsync(javaPath,
            new[] { "-jar", path, "--help" }, "/tmp",
            line => Console.WriteLine("  | " + line));
        Console.WriteLine($"--help 退出码：{code}");
    }
    else
    {
        Console.WriteLine($"没找到 Java：{javaPath}");
    }

    return;
}

if (args.Length > 1 && args[0] == "fabric")
{
    var game = args.Length > 2 ? args[2] : "1.20.1";
    using var hc2 = new HttpClient();
    using var mc2 = new ManifestClient(hc2);

    var fabric = LoaderMetaService.Fabric;
    var loaders = await fabric.GetLoadersAsync(game);
    var loader = loaders.First(l => l.Stable);
    Console.WriteLine($"Fabric loader：{loader.Version}（共 {loaders.Count} 个）");

    var profile = await fabric.GetProfileAsync(game, loader.Version);
    Console.WriteLine($"profile：{profile.Id}，inheritsFrom={profile.InheritsFrom}，库 {profile.Libraries.Count}");

    var mf2 = await mc2.GetManifestAsync();
    var parentEntry = mf2.Versions.First(v => v.Id == game);
    var (parent, _) = await mc2.GetVersionWithJsonAsync(parentEntry.Url);

    var merged = VersionMerger.Merge(profile, parent);
    Console.WriteLine($"合并后：id={merged.Id}，mainClass={merged.MainClass}");
    Console.WriteLine($"库：{parent.Libraries.Count} + {profile.Libraries.Count} → {merged.Libraries.Count}");
    Console.WriteLine($"参数：game={merged.Arguments?.Game?.Count}，jvm={merged.Arguments?.Jvm?.Count}");
    Console.WriteLine($"clientVersionId={merged.ClientVersionId}，assetIndex={merged.AssetIndex?.Id}");

    var ins3 = new VersionInstaller("/tmp/ytlauncher-fabric", new FileDownloader(hc2), mc2);
    var resolved = merged.Libraries.Select(l => ins3.ResolveLibrary(l)).ToList();
    var usable = resolved.Count(f => f is not null);
    var noUrl = resolved.Count(f => f is not null && f.Url is null);

    Console.WriteLine($"当前系统可用库：{usable}，其中无下载地址：{noUrl}（应为 0）");
    Console.WriteLine($"示例地址：{resolved.First(f => f is not null && f.Url is not null).Url}");
    return;
}

if (args.Length > 1 && args[0] == "resume")
{
    var id = args.Length > 2 ? args[2] : "1.6.4";
    using var hc = new HttpClient();
    using var mc = new ManifestClient(hc);
    var mf = await mc.GetManifestAsync();
    var e = mf.Versions.First(v => v.Id == id);
    var (ver, _) = await mc.GetVersionWithJsonAsync(e.Url);

    // 找一个有 sha1 的库文件
    var lib = ver.Libraries.Select(l => l.Downloads?.Artifact).First(a => a is { Url: not null, Sha1: not null });
    var dir = "/tmp/yt-resume";
    Directory.CreateDirectory(dir);
    var jarPath = Path.Combine(dir, "target.jar");
    var part = jarPath + ".part";

    var dl = new FileDownloader(hc);
    if (!File.Exists(jarPath))
        await dl.DownloadAsync(lib.Url!, jarPath, lib.Sha1);

    // 造一个"下载到一半"的残片：取前 40%
    var bytes = await File.ReadAllBytesAsync(jarPath);
    var half = bytes.Length * 4 / 10;
    await File.WriteAllBytesAsync(part, bytes.Take(half).ToArray());
    File.Delete(jarPath);

    var sw = Stopwatch.StartNew();
    await dl.DownloadAsync(lib.Url!, jarPath, lib.Sha1);
    sw.Stop();

    Console.WriteLine($"续传点：{dl.LastResumeOffset} 字节 / 总大小 {bytes.Length}");
    Console.WriteLine($"结果：{new FileInfo(jarPath).Length} 字节，SHA1 {(FileDownloader.FileMatches(jarPath, lib.Sha1!) ? "匹配" : "不匹配")}");
    Console.WriteLine($"用时 {sw.ElapsedMilliseconds} ms");

    // 并发下载同一路径：验证串行化不会写坏文件
    var dup = Path.Combine(dir, "dup.jar");
    File.Delete(dup);
    File.Delete(dup + ".part");
    await Task.WhenAll(
        dl.DownloadAsync(lib.Url!, dup, lib.Sha1),
        dl.DownloadAsync(lib.Url!, dup, lib.Sha1));
    Console.WriteLine($"并发同路径：{(FileDownloader.FileMatches(dup, lib.Sha1!) ? "OK" : "文件损坏")}");

    // 旧安装兼容：删掉标记后应能靠库校验判定为已安装
    if (Directory.Exists("/tmp/yt-install-1.6.4/versions/1.6.4"))
    {
        var marker = "/tmp/yt-install-1.6.4/versions/1.6.4/.complete";
        if (File.Exists(marker)) File.Delete(marker);
        var ins2 = new VersionInstaller("/tmp/yt-install-1.6.4", new FileDownloader(hc), mc);
        Console.WriteLine($"旧安装兼容：IsInstalled={ins2.IsInstalled("1.6.4")}，补写标记={File.Exists(marker)}");
    }

    return;
}

using var http = new HttpClient();
using var manifest = new ManifestClient(http);

Console.WriteLine("== 拉取版本清单 ==");
var m = await manifest.GetManifestAsync();
Console.WriteLine($"版本总数：{m.Versions.Count}");
Console.WriteLine($"最新正式版：{m.Latest?.Release}，最新快照：{m.Latest?.Snapshot}");

var target = args.Length > 0 ? args[0] : m.Latest?.Release ?? throw new Exception("清单为空");
var entry = m.Versions.FirstOrDefault(v => v.Id == target)
            ?? throw new Exception($"找不到版本 {target}");

Console.WriteLine();
Console.WriteLine($"== 解析 {entry.Id} ==");
var (version, rawJson) = await manifest.GetVersionWithJsonAsync(entry.Url);
Console.WriteLine($"mainClass：{version.MainClass}");
Console.WriteLine($"库数量：{version.Libraries.Count}（当前系统可用 {version.Libraries.Count(l => RuleEvaluator.IsAllowed(l.Rules))}）");
Console.WriteLine($"资源索引：{version.AssetIndex?.Id}");
Console.WriteLine($"需要的 Java：{JavaLocator.RequiredMajor(version)}");

var installer2 = new VersionInstaller("/tmp/ytlauncher-probe", new FileDownloader(http), manifest);

var launcher = new MinecraftLauncher(installer2);
var auth = new AuthResult("Dev", "0123456789abcdef0123456789abcdef", "fake-token");
var opts = launcher.CreateOptions(version, auth, new JavaInfo("java", 17), "/tmp/ytlauncher-probe/game");

Console.WriteLine();
Console.WriteLine("== classpath ==");
var cp = opts.ClassPath.Split(Path.PathSeparator);
Console.WriteLine($"共 {cp.Length} 项，前 3 项：");
foreach (var item in cp.Take(3)) Console.WriteLine("  " + item);

var argv = ArgumentBuilder.Build(version, opts);
Console.WriteLine();
Console.WriteLine($"== 启动参数（共 {argv.Count} 项，显示前 20）==");
foreach (var a in argv.Take(20)) Console.WriteLine("  " + a);

Directory.CreateDirectory("/tmp/ytlauncher-probe");
File.WriteAllText("/tmp/ytlauncher-probe/last-version.json", rawJson);
Console.WriteLine();
Console.WriteLine("版本 json 已保存到 /tmp/ytlauncher-probe/last-version.json");

static void RunSelfTest()
{
    var failed = 0;

    void Check(string name, bool condition)
    {
        Console.WriteLine($"{(condition ? "PASS" : "FAIL")}  {name}");
        if (!condition) failed++;
    }

    // Maven 路径换算
    Check("maven 普通坐标",
        VersionInstaller.MavenToPath("org.lwjgl:lwjgl:3.3.1") == "org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1.jar");
    Check("maven natives 坐标",
        VersionInstaller.MavenToPath("org.lwjgl:lwjgl:3.3.1:natives-windows") ==
        "org/lwjgl/lwjgl/3.3.1/lwjgl-3.3.1-natives-windows.jar");

    // 崩溃分析
    var oom = CrashAnalyzer.Analyze(1, new[] { "java.lang.OutOfMemoryError: Java heap space" });
    Check("OOM 识别", oom.IsProblem && oom.Summary.Contains("内存"));

    var normal = CrashAnalyzer.Analyze(0, new[] { "Stopping!" });
    Check("正常退出", !normal.IsProblem);

    var unknown = CrashAnalyzer.Analyze(2, new[] { "something odd" });
    Check("未知退出码有兜底", unknown.IsProblem && unknown.Summary.Contains("2"));

    // 规则语义（与官方一致：默认拒绝、按顺序覆盖、无规则放行）
    static YTLauncher.Core.Models.Rule Allow(string? os = null) => new()
    { Action = "allow", Os = os is null ? null : new YTLauncher.Core.Models.RuleOs { Name = os } };
    static YTLauncher.Core.Models.Rule Deny(string? os = null) => new()
    { Action = "disallow", Os = os is null ? null : new YTLauncher.Core.Models.RuleOs { Name = os } };

    Check("无规则 → 允许", RuleEvaluator.IsAllowed(null));
    Check("只有 allow → 允许", RuleEvaluator.IsAllowed(new[] { Allow() }));
    Check("allow 但只限 osx（非 macOS）→ 拒绝",
        OperatingSystem.IsMacOS() || !RuleEvaluator.IsAllowed(new[] { Allow("osx") }));
    Check("allow 后 disallow → 拒绝",
        !RuleEvaluator.IsAllowed(new[] { Allow(), Deny() }));
    Check("disallow 不匹配时保持默认拒绝",
        RuleEvaluator.IsAllowed(new[] { Deny("plan9") }) == false);

    // features 规则：不支持的 feature 一律判定为不命中（否则会把 --width 传成空值）
    var featureRule = new YTLauncher.Core.Models.Rule
    {
        Action = "allow",
        Features = new Dictionary<string, bool> { ["has_custom_resolution"] = true }
    };
    Check("不支持的 feature 不命中", !RuleEvaluator.IsAllowed(new[] { featureRule }));

    // 合并：natives 变体不能顶掉本体 jar（classifier 要算进 key）
    var parentLibs = new List<YTLauncher.Core.Models.Library>
    {
        new() { Name = "org.lwjgl:lwjgl:3.3.1" },
        new() { Name = "org.lwjgl:lwjgl:3.3.1:natives-windows" }
    };
    var childLibs = new List<YTLauncher.Core.Models.Library>
    {
        new() { Name = "org.lwjgl:lwjgl:3.3.4" },
        new() { Name = "org.lwjgl:lwjgl:3.3.4:natives-windows" }
    };
    var mergedLibs = VersionMerger.Merge(
        new YTLauncher.Core.Models.VersionDetail { Id = "child", Libraries = childLibs },
        new YTLauncher.Core.Models.VersionDetail { Id = "parent", Libraries = parentLibs });

    Check("natives 变体不顶掉本体 jar",
        mergedLibs.Libraries.Count == 2
        && mergedLibs.Libraries.Any(l => l.Name == "org.lwjgl:lwjgl:3.3.4")
        && mergedLibs.Libraries.Any(l => l.Name == "org.lwjgl:lwjgl:3.3.4:natives-windows"));

    // 路径穿越防护
    var vi = new VersionInstaller("/tmp/yt-selftest", new FileDownloader(), new ManifestClient());
    var evil = vi.ArtifactPath(new YTLauncher.Core.Models.Artifact { Path = "../../evil.jar" }, "a:b:1");
    var libRoot = Path.GetFullPath("/tmp/yt-selftest/libraries") + Path.DirectorySeparatorChar;
    Check("库路径不越界", evil.StartsWith(libRoot, StringComparison.OrdinalIgnoreCase));

    var remoteName = new ModrinthFile("u", "..\\..\\evil.jar", 0, null).SafeFileName;
    Check("远端文件名只取 basename", remoteName == "evil.jar");

    // 参数替换
    var vars = new Dictionary<string, string> { ["auth_player_name"] = "Steve", ["game_directory"] = @"C:\a b" };
    Check("占位符替换", ArgumentBuilder.Substitute("--username ${auth_player_name}", vars) == "--username Steve");
    Check("未知占位符清空", ArgumentBuilder.Substitute("--x ${unknown_var}", vars) == "--x ");

    Console.WriteLine();
    Console.WriteLine(failed == 0 ? "全部通过" : $"{failed} 项失败");
    Environment.ExitCode = failed == 0 ? 0 : 1;
}
