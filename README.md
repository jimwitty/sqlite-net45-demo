# SqliteNet45Demo —— SQLite 演示程序（C# 5.0 / .NET Framework 4.5）

一个控制台演示程序，用官方 ADO.NET 提供程序 **System.Data.SQLite** 完整演示
SQLite 的新增、修改、删除、查询及批量操作。工程为 VS2013 老式格式，
目标框架 .NET Framework 4.5，可在 Windows 7 SP1 及以上运行。

## 环境要求

| 项目 | 要求 |
|---|---|
| 操作系统 | Windows 7 SP1 / Windows 8 / 10 / 11（x86 或 x64 均可） |
| 运行时 | .NET Framework 4.5 或更高 4.x（4.5~4.8 为就地升级，装任一版本即可） |
| 开发工具 | Visual Studio 2013（更高版本亦可打开，会提示保持原目标框架即可） |
| NuGet 包 | System.Data.SQLite.Core 1.0.119.0（经 packages.config 还原） |

## 编译与运行

1. 用 VS2013 打开 `SqliteNet45Demo.sln`；
2. 右键解决方案 →「还原 NuGet 包」（或生成时自动还原），
   NuGet 会下载 System.Data.SQLite.Core 及其依赖 Stub 包到 `packages` 目录；
3. 按 F5 运行。程序会在 exe 同目录生成 `demo.db` 并依次执行 11 个演示段，
   每段带自检，全部通过时退出码为 0。

> 若还原后生成报「找不到 System.Data.SQLite.dll」：多半是本机 NuGet 还原出的
> 包文件夹版本号与工程文件中的路径不一致。在 VS 中打开「管理 NuGet 包」，
> 卸载再重新安装 System.Data.SQLite.Core 一次，引用路径会自动修正。

## 演示内容与代码位置

| 演示段 | 内容 | 代码位置 |
|---|---|---|
| 1 | 建表（IF NOT EXISTS、唯一约束、索引） | `UserRepository.CreateTableIfNotExists` |
| 2 | 单条新增 + 回填自增 Id、按 Id 查询、查不存在返回 null | `Insert` / `GetById` |
| 3 | 批量新增 1000 条（单事务 + 命令复用，附耗时） | `InsertBatch` |
| 4 | 条件查询、分页查询（LIMIT/OFFSET）、聚合统计 | `QueryByAgeAndName` / `QueryPaged` / `GetStatistics` |
| 5 | 单条修改（受影响行数判断「改无此人」） | `Update` |
| 6 | 批量修改：一条语句整批、事务内逐条不同值 | `IncreaseAgeForUsersYoungerThan` / `UpdateAgesBatch` |
| 7 | 单条删除 | `DeleteById` |
| 8 | 批量删除（IN + 逐个参数占位符） | `DeleteBatch` |
| 9 | 事务回滚（唯一约束冲突时整批撤销） | `InsertTwoWithSecondDuplicatingEmail` |
| 10 | 参数化防注入（`DROP TABLE` 载荷只被当作数据） | `Program.DemoSqlInjectionDefense` |
| 11 | 清空 + VACUUM 回收空间 | `ClearAllAndVacuum` |

连接设置（WAL 日志模式、外键开关、同步级别）在 `UserRepository` 构造函数中，
每项都有注释说明取舍理由。

## AnyCPU 与部署分发注意事项（重点）

本程序编译为 **AnyCPU**：同一份 exe 在 32 位和 64 位 Windows 上都能运行。
原理是托管代码本身与位数无关，真正决定位数的是原生互操作库
`SQLite.Interop.dll` —— System.Data.SQLite 为此准备了 x86、x64 两份，
运行时按**当前进程的位数**自动选载。部署时必须注意以下几点：

1. **两个子文件夹必须与 exe 一起分发，且不能改名、不能挪位置。**
   生成输出目录结构如下，缺一不可：

   ```
   SqliteNet45Demo.exe
   SqliteNet45Demo.exe.config
   System.Data.SQLite.dll
   x86\SQLite.Interop.dll     <- 32 位进程加载这一份
   x64\SQLite.Interop.dll     <- 64 位进程加载这一份
   ```

   只拷 exe（或漏拷子文件夹）会在首次打开连接时抛
   `DllNotFoundException` / `BadImageFormatException`。

2. **选载依据是进程位数，不是操作系统位数。**
   64 位 Windows 上若进程以 32 位运行（例如 IIS 应用程序池勾选了
   「启用 32 位应用程序」、或 exe 被强制以 32 位启动），加载的是 x86 那份。
   AnyCPU 的价值正在于此：两种进程形态都能跑，不必为目标机器另编一份。

3. **目标机器不需要安装 VC++ 运行库。**
   本项目使用的 SQLite.Interop.dll（1.0.119.0）经 dumpbin 核查，
   导入表仅含 mscoree.dll、WINTRUST.dll、KERNEL32.dll、USER32.dll、
   ADVAPI32.dll —— VC++ 运行库为静态链接，目标机无需预装
   Visual C++ Redistributable。其子系统版本为 6.00，Windows 7 可直接加载。

4. **目标机器只需 .NET Framework 4.5+。**
   Windows 7 SP1 自带 .NET Framework 3.5.1，需另行安装 4.5（或 4.8，
   4.x 系列就地升级、装高版本即可运行本程序）。Windows 8.1/10/11
   已自带 4.x，无需额外安装。

5. **数据库文件与权限。**
   程序在 exe 同目录创建 `demo.db`（WAL 模式还会生成 `demo.db-wal`、
   `demo.db-shm` 两个附属文件，属正常现象，勿在运行中删除）。
   若程序部署在只读目录（如 `C:\Program Files` 且以标准用户运行），
   应把数据库路径改到可写目录（如 `%ProgramData%` 或用户 AppData），
   否则打开连接会因无法创建文件而失败。

6. **改成固定位数时的差异（供参考）。**
   若把平台改成 x86，程序在 64 位系统上以 WOW64 32 位进程运行，
   只需保留 x86 子文件夹；改成 x64 则只能在 64 位系统运行，
   只需保留 x64 子文件夹。AnyCPU + 双文件夹是最省事的通用分发形态，
   本示例即采用此形态。

## 代码约束说明

- 全部源码只用 **C# 5.0** 语法（无字符串插值、`?.`、`nameof`、表达式体成员等
  C# 6.0+ 特性），VS2013 可直接编译；
- 所有 SQL 均使用参数化绑定，禁止字符串拼接用户输入；
- 时间字段以 `yyyy-MM-dd HH:mm:ss` 文本存储，字典序即时间序，任何工具可读。
