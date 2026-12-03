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

全程从 0 开始：删旧库 → 打开连接自动建库文件 → 建表 → 一路操作到底。
每段带自检断言，全部通过时退出码为 0。

### 基础段（Program.cs / UserRepository.cs）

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

### 进阶段（AdvancedDemos.cs）

| 演示段 | 内容 | 代码位置 |
|---|---|---|
| 12 | 数据类型：五种存储类、类型亲和性、NULL 与空串、浮点误差、日期三种存法 | `Demo12DataTypes` |
| 13 | 主键与自增：INTEGER PRIMARY KEY 与 AUTOINCREMENT 对比、复合主键、RETURNING、WITHOUT ROWID | `Demo13PrimaryKeys` |
| 14 | 索引：单列/复合（最左前缀）/部分/表达式/唯一，EXPLAIN QUERY PLAN 前后对比 | `Demo14Indexes` |
| 15 | 外键与约束：ON DELETE CASCADE、CHECK、DEFAULT、foreign_key_check | `Demo15ForeignKeysAndConstraints` |
| 16 | 视图：联表聚合视图、INSTEAD OF 触发器实现可写视图 | `Demo16Views` |
| 17 | 触发器：AFTER 审计日志、BEFORE + RAISE(ABORT) 校验拦截 | `Demo17Triggers` |
| 18 | 内置函数：字符串/数值/日期/聚合/条件五类速览 | `Demo18BuiltinFunctions` |
| 19 | 自定义函数：标量（手机号脱敏、金额中文大写）+ 聚合（加权平均） | `Demo19CustomFunctions` |
| 20 | CTE 递归查询（组织树路径）+ 窗口函数分组排名 | `Demo20CteAndWindowFunctions` |
| 21 | 字符串与编码：数据库编码、length 语义、NOCASE 边界、码点序与自定义拼音排序 | `Demo21StringEncoding` |
| 22 | 收尾检查：integrity_check、对象清单、文件大小 | `Demo22FinalChecks` |
| 23 | ORM 操作（PetaPoco）：实体映射、Insert/Update/Delete、分页、Sql.Builder、事务批量、IN 列表 | `OrmDemos.RunAll` |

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

---

# SQLite 使用说明

以下各节与演示段一一对应，读说明时可对照运行输出理解。

## 1. 数据库与连接

SQLite 没有服务器进程，数据库就是一个文件。打开连接即「建库」：
文件不存在自动创建，存在则直接打开。连接字符串常用选项：

| 选项 | 含义 |
|---|---|
| `Data Source` | 数据库文件路径（相对路径相对于进程工作目录，建议用绝对路径） |
| `Version=3` | 文件格式版本，固定填 3 |
| `Journal Mode=WAL` | 预写日志模式：读写互不阻塞，并发读性能好，推荐开启 |
| `Synchronous=Normal` | WAL 下的安全/速度平衡点；绝对不能丢数据用 Full |
| `Foreign Keys=true` | 开启外键强制（默认关闭，连接级开关） |
| `Pooling` | 连接池，默认开启；池化连接复用时注意 PRAGMA 状态残留 |

WAL 模式会产生 `数据库文件-wal`、`数据库文件-shm` 两个附属文件，属正常现象，
备份/拷贝数据库时应先关闭连接或用在线备份 API，不要只拷主文件。

## 2. 数据类型与类型亲和性（演示 12）

SQLite 只有五种**存储类**，列声明的类型只决定**亲和性**（写入时尽量转换）：

| 存储类 | 说明 | 对应 C# 类型 |
|---|---|---|
| NULL | 空值 | `DBNull.Value` / 可空类型 |
| INTEGER | 1~8 字节有符号整数 | `long`（读回统一为 Int64） |
| REAL | 8 字节 IEEE 754 浮点 | `double` |
| TEXT | 文本，库内按数据库编码存储 | `string` |
| BLOB | 原样字节 | `byte[]` |

亲和性规则（由列声明类型中的关键词决定）：

| 声明含 | 亲和性 | 行为 |
|---|---|---|
| INT | INTEGER | 能转整数就转（如 '123'→123），转不了原样存文本 |
| CHAR / CLOB / TEXT | TEXT | 数值会被转成文本存储 |
| BLOB 或无类型 | BLOB | 不做任何转换，原样存 |
| REAL / FLOA / DOUB | REAL | 转为浮点 |
| 其余（NUMERIC、DECIMAL、BOOLEAN、DATETIME 等） | NUMERIC | 先试整数、再试浮点、都不行原样存 |

要点：

- **灵活类型**：INTEGER 列可以存进文本 'abc' 而不报错。强类型校验要在应用层做，
  或用 CHECK 约束兜底（如 `CHECK(typeof(Col)='integer')`）。
- `typeof(列)` 返回某值的实际存储类，排查类型问题先看它。
- **没有布尔/日期类型**：布尔用 INTEGER 0/1；日期三种存法——TEXT
  （`yyyy-MM-dd HH:mm:ss`，可读、字典序即时间序）、INTEGER（Unix 时间戳，
  计算方便）、REAL（儒略日，`julianday()` 原生）。同一库内统一一种。
- **金额不要用 REAL**：二进制浮点存不准十进制小数（0.1+0.2≠0.3）。
  惯例是以「分」为单位存 INTEGER，或存 TEXT 后用 decimal 解析。
- NULL 与空字符串 '' 不同：`IS NULL` 只匹配前者，`length(NULL)` 为 NULL。

## 3. 主键与自增键（演示 13）

- `INTEGER PRIMARY KEY` 是 rowid 的别名：不给值时自动取 max(rowid)+1，
  **删除最大行后新行会复用该值**。
- `INTEGER PRIMARY KEY AUTOINCREMENT` 改用 sqlite_sequence 表记录历史最大值，
  **永不复用**，代价是每次插入多一次表更新。一般业务用前者即可，
  只有「Id 绝不能重复出现」（如对外单号）时才用后者。
- 复合主键 `PRIMARY KEY(A, B)` 适合关联表；`WITHOUT ROWID` 表以主键组织存储，
  无 rowid，适合文本主键、以主键查询为主的表。
- 取新 Id：`SELECT last_insert_rowid()`（本连接最近一次插入）；
  3.35+ 可用 `INSERT ... RETURNING Id` 一步到位。

## 4. 索引（演示 14）

- 索引让等值/范围查询从全表扫描（SCAN）变索引查找（SEARCH），
  用 `EXPLAIN QUERY PLAN` 看实际路径；代价是占空间、写入变慢。
- **复合索引最左前缀**：`(A, B)` 能加速 A、A+B，加速不了只查 B。
- **部分索引** `WHERE 条件` 只索引部分行，适合「只查活跃数据」类场景。
- **表达式索引** `ON 表(upper(列))` 让函数表达式查询也能走索引，
  查询表达式必须与索引表达式一致。
- **唯一索引**兼作唯一约束。外键列、常作 WHERE/ORDER BY 的列应建索引；
  小表（几百行）建索引收益不大。
- `PRAGMA index_list(表)` 查看索引清单；`ANALYZE` 生成统计信息帮助优化器选计划。

## 5. 外键与约束（演示 15）

- 外键 `REFERENCES 父表(列) ON DELETE CASCADE / SET NULL / RESTRICT`；
  **每连接默认关闭**，须 `PRAGMA foreign_keys=ON`（连接字符串可开）。
- `CHECK(条件)` 做行级校验；`DEFAULT 值` 给默认值；`NOT NULL`、`UNIQUE` 同理。
- `PRAGMA foreign_key_check` 全库查外键违规；`PRAGMA integrity_check` 查结构完整性。

## 6. 视图（演示 16）

- 视图是保存的 SELECT，用法同表，适合封装联表/聚合口径、对外屏蔽基表结构。
- SQLite 视图**默认只读**；给视图建 `INSTEAD OF INSERT/UPDATE/DELETE` 触发器
  后可写，触发器内把写操作转译到基表（`NEW`/`OLD` 是视图行）。

## 7. 触发器（演示 17）

- 时机：BEFORE / AFTER / INSTEAD OF；事件：INSERT / UPDATE（可 `OF 列`）/ DELETE。
- `WHEN 条件` 控制是否触发；`OLD`/`NEW` 是改动前/后的整行。
- 校验拦截：BEFORE 触发器里 `SELECT RAISE(ABORT, '错误信息')` 中止语句并报错；
  `RAISE(IGNORE)` 则静默跳过当前行。
- 典型用途：审计日志、派生字段维护、跨表一致性、视图可写化。
  触发器逻辑对调用方不可见，滥用会让问题难排查，宜克制并写注释。

## 8. 函数（演示 18、19）

内置函数常用速查：

| 类别 | 函数 | 说明 |
|---|---|---|
| 字符串 | `length(x)` | 字符（码点）数；字节数用 `length(CAST(x AS BLOB))` |
| | `substr(x, 起, 长)` | 截取，起始 1-based，负数从尾数 |
| | `upper/lower` | 仅 ASCII 大小写转换 |
| | `replace/instr/trim` | 替换 / 查找位置 / 去空白 |
| | `printf(格式, ...)` | C 风格格式化 |
| 数值 | `abs/round(x[,位])` | 绝对值 / 四舍五入 |
| | `max/min(a,b,...)` | 多参数取极值（标量版） |
| 日期 | `date/datetime/time(值, 修正...)` | 如 `date('now','+30 days')` |
| | `strftime(格式, 值)` | 格式化，`%s` 为 Unix 时间戳 |
| | `julianday(值)` | 儒略日，相减得天数差 |
| 聚合 | `count/sum/avg/max/min` | 空表时 count=0，其余为 NULL |
| | `group_concat(x[, 分隔])` | 多行拼成一个字符串 |
| 条件 | `coalesce/ifnull` | 取第一个非空 |
| | `CASE WHEN ... THEN ... END` | 分支 |
| | `iif(条件, 真值, 假值)` | 三目，3.32+ |
| 杂项 | `typeof(x)` | 实际存储类 |
| | `randomblob(n)` / `hex(x)` | 随机字节 / 十六进制 |
| | `last_insert_rowid()` | 本连接最近插入的自增 Id |

**自定义函数**：宿主程序可把自己的函数注册进引擎（演示 19）——
派生 `SQLiteFunction`、标特性、重写 `Invoke`（标量）或 `Step`+`Final`（聚合），
再 `connection.BindFunction(...)` 绑到连接。注意：自定义函数只存在于当前连接，
不随数据库文件保存，换连接/换程序需重新注册。

## 9. CTE 与窗口函数（演示 20）

- CTE：`WITH 名称 AS (子查询) SELECT ...`，把复杂查询拆成命名步骤；
  `WITH RECURSIVE` 可遍历树形结构（组织架构、分类树、路径计算）。
- 窗口函数（3.25+）：`ROW_NUMBER()/RANK()/DENSE_RANK()` 分组排名，
  `SUM(x) OVER (PARTITION BY ... ORDER BY ...)` 分组累计；
  「每组取第一名」= 子查询加 `ROW_NUMBER()` 过滤 =1。

## 10. 字符串与编码（演示 21）

与 MySQL 的关键差异：

| 方面 | MySQL | SQLite |
|---|---|---|
| 字符集层级 | 服务器/库/表/列多级（utf8mb4 等） | **只有数据库级编码**一个开关 |
| 编码可选 | utf8mb4、gbk、latin1 等 | UTF-8 / UTF-16le / UTF-16be |
| 修改时机 | 可随时 ALTER | **建库时定死**（空库建表前 `PRAGMA encoding=`），之后不可改 |
| 排序规则 | 列级 collation（utf8mb4_unicode_ci 等，含语言规则） | 内置 BINARY / NOCASE / RTRIM 三种，其余靠自定义 |
| 连接字符集 | 需协商（SET NAMES） | 无此概念，提供程序自动转换 |

SQLite 侧要点：

- .NET `string`（UTF-16）与库内编码（默认 UTF-8）由 System.Data.SQLite
  自动互转，中文、emoji 存取无损，代码层不用做任何编码处理。
- `length()` 数**字符（码点）**：`length('你好')=2`，字节数是
  `length(CAST('你好' AS BLOB))=6`；emoji 计 1 个字符。
  做定宽截断、按字节限长时务必分清。
- `LIKE` 与 `COLLATE NOCASE` 的大小写不敏感**仅对 ASCII 有效**：
  `'Ä'='ä' COLLATE NOCASE` 为假。需要全 Unicode 折叠时用自定义排序规则。
- 默认 `ORDER BY` 按 Unicode 码点排序，**不是拼音序**：
  张(U+5F20) < 李(U+674E) < 王(U+738B)。中文按拼音排序需自定义排序规则
  （演示 21 的 PINYIN_FIRST）或另存拼音字段建索引。
- 自定义排序规则：派生 `SQLiteFunction`、FuncType=Collation、重写 `Compare`，
  查询时 `ORDER BY 列 COLLATE 规则名`；建索引时也可指定，
  之后按该规则排序可走索引。
- SQL 脚本文件建议存 UTF-8（无 BOM 最稳妥）；数据库文件本身无 BOM 概念。
- BLOB 列存原始字节，不参与任何编码转换，适合存图片、加密数据等。

## 11. ORM：用 PetaPoco 操作 SQLite（演示 23）

ORM（Object-Relational Mapping，对象关系映射）把「表和行」与「类和对象」自动对应：程序员操作对象，框架负责生成 SQL、绑定参数、把结果集填回对象，省去手写 ADO.NET 时开命令、绑参数、读 DataReader、逐列赋值三类样板代码。

本演示选用 **PetaPoco**（5.1.306），一个「微型 ORM」：只做映射与 SQL 构建，不做变更追踪、不翻译 LINQ，SQL 仍由程序员书写，复杂查询不受框架束缚。它以单个 .cs 源文件形式分发（`SqliteNet45Demo/Models/PetaPoco.cs`，Apache-2.0 协议，文件头保留版权声明），其官方 NuGet 包本身即源码包；该版源码经实测可在 C# 5.0 / .NET Framework 4.5 下编译，故直接随工程分发、不走 NuGet 还原。

连接方式：把现成的 `SQLiteConnection` 交给 `new Database(connection)`，PetaPoco 按连接类型自动识别 SQLite 提供程序，无需在 App.config 注册 DbProviderFactory。

实体映射用特性声明：`[TableName]` 表名、`[PrimaryKey("Id", AutoIncrement = true)]` 主键与自增回填、`[Column("Name")]` 属性名与列名对齐、`[ResultColumn]` 只从查询结果填充的计算列、`[Ignore]` 不参与映射的纯程序属性。ORM 不负责建表，表结构仍由 SQL 定义。

演示覆盖：`Insert`（回填自增 Id）、`Fetch/Query/Single/SingleOrDefault/Exists` 查询、`Update` 全字段与指定列、`Page` 分页（一次返回数据与总条数/总页数）、`Sql.Builder` 动态条件（参数自动绑定，防注入不丢）、事务内批量插入 1000 条并与演示 3 的原生 ADO.NET 耗时对照（ORM 的开销在映射与 SQL 生成）、`Execute` 原生 SQL 批量修改、集合参数自动展开 `IN (@0)` 列表、`Delete<T>` 按条件批量删除、`DateTime` 属性与 TEXT 列的无损往返。

与手写 ADO.NET 的取舍：ORM 显著减少样板代码、映射错误更少；代价是每行多一层映射开销，且生成 SQL 的细节不如手写可控。经验法则：常规增删改查用 ORM 提效，性能敏感的批量路径与复杂查询保留手写 SQL（PetaPoco 的 `Execute/Query` 可直接跑原生 SQL，两者可混用）。

## 12. 没有存储过程，怎么办

SQLite 引擎**不支持存储过程**（无 CREATE PROCEDURE）。替代组合：

| 存储过程的典型用途 | SQLite 替代 |
|---|---|
| 封装常用查询 | 视图（演示 16） |
| 写操作自动化/审计 | 触发器（演示 17） |
| 复杂查询逻辑 | CTE + 窗口函数（演示 20） |
| 自定义计算 | 自定义函数（演示 19，连接级注册） |
| 业务流程编排 | 应用层仓储方法 + 参数化命令 + 事务（本程序 UserRepository） |

把业务逻辑放在应用层还有个好处：可调试、可单测、可版本管理，
这也是 SQLite 官方推荐的用法（引擎保持精简，逻辑归应用）。

## 13. 与 MySQL / SQL Server 的主要差异速览

| 方面 | SQLite | MySQL / SQL Server |
|---|---|---|
| 部署 | 单文件、嵌入进程、零配置 | 独立服务器进程，需安装运维 |
| 并发写 | 同一时刻一个写者（WAL 下多读一写） | 行级锁，高并发写 |
| 类型 | 灵活类型 + 亲和性 | 强类型列 |
| 存储过程 | 无 | 有 |
| 字符集 | 库级编码，UTF-8/16 | 多级字符集与排序规则 |
| 自增 | INTEGER PRIMARY KEY / AUTOINCREMENT | AUTO_INCREMENT / IDENTITY |
| 分页 | LIMIT n OFFSET m | LIMIT / OFFSET FETCH |
| 适用 | 桌面/移动应用、嵌入式、单机工具、测试 | 多用户服务端、跨机共享数据 |

## 14. 常用 PRAGMA 速查

| PRAGMA | 用途 |
|---|---|
| `PRAGMA encoding;` | 查看数据库编码 |
| `PRAGMA journal_mode=WAL;` | 设置日志模式 |
| `PRAGMA foreign_keys=ON;` | 开启外键强制（连接级） |
| `PRAGMA integrity_check;` | 结构完整性检查，正常返回 ok |
| `PRAGMA foreign_key_check;` | 外键违规检查 |
| `PRAGMA table_info(表);` | 查看列定义 |
| `PRAGMA index_list(表);` | 查看索引清单 |
| `PRAGMA user_version;` | 应用自定义版本号，常用于 schema 迁移标记 |
