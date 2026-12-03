using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Diagnostics;
using PetaPoco;

namespace SqliteNet45Demo
{
    /// <summary>
    /// 演示 23：使用轻量 ORM 框架 PetaPoco 操作 SQLite。
    ///
    /// 什么是 ORM（Object-Relational Mapping，对象关系映射）：
    /// 把数据库的「表和行」与程序里的「类和对象」自动对应起来，
    /// 程序员操作对象，框架负责生成 SQL、绑定参数、把结果集填回对象，
    /// 省去手写 ADO.NET 时大量重复的样板代码（开命令、绑参数、读 DataReader、逐列赋值）。
    ///
    /// PetaPoco 是「微型 ORM」（Micro-ORM）：只做映射与 SQL 构建，
    /// 不做变更追踪、不翻译 LINQ，SQL 仍由程序员掌控，框架只消灭样板代码。
    /// 它以单个 .cs 源文件形式分发（Models\PetaPoco.cs，Apache-2.0 协议），
    /// 本工程使用 5.1.306 版；该版源码经实测可在 C# 5.0 / .NET Framework 4.5 下编译。
    ///
    /// 连接方式：把现成的 SQLiteConnection 直接交给 PetaPoco 的 Database，
    /// 它按连接类型自动识别 SQLite 提供程序，无需在 App.config 注册 DbProviderFactory。
    /// </summary>
    internal static class OrmDemos
    {
        /// <summary>
        /// ORM 实体：用特性声明与表的映射关系。
        /// TableName 指定表名；PrimaryKey 指定主键列并声明自增（插入后框架回填新 Id）；
        /// Column 把属性名与列名对齐（属性 DisplayName 对应列 Name）；
        /// ResultColumn 表示「只从查询结果填充、不参与写操作」的计算列；
        /// Ignore 表示完全不参与映射的纯程序属性。
        /// </summary>
        [TableName("OrmUsers")]
        [PrimaryKey("Id", AutoIncrement = true)]
        public class OrmUser
        {
            public long Id { get; set; }

            [Column("Name")]
            public string DisplayName { get; set; }

            public int Age { get; set; }
            public string Email { get; set; }
            public DateTime CreatedAt { get; set; }

            [ResultColumn]
            public string AgeGroup { get; set; }

            [Ignore]
            public string Summary
            {
                get { return DisplayName + "（" + Age + "岁）"; }
            }
        }

        public static void RunAll(string databasePath)
        {
            Program.PrintSection("演示 23：ORM 操作（PetaPoco）——增删改查、分页与批量");

            SQLiteConnectionStringBuilder builder = new SQLiteConnectionStringBuilder();
            builder.DataSource = databasePath;
            builder.Version = 3;
            builder.JournalMode = SQLiteJournalModeEnum.Wal;
            builder.SyncMode = SynchronizationModes.Normal;
            builder.ForeignKeys = true;

            using (SQLiteConnection connection = new SQLiteConnection(builder.ToString()))
            {
                connection.Open();
                RunAllCore(connection);
            }
        }

        private static void RunAllCore(SQLiteConnection connection)
        {

            // ORM 不负责建表：表结构仍由 SQL 定义（或迁移工具维护），框架只做数据存取。
            using (SQLiteCommand create = connection.CreateCommand())
            {
                create.CommandText =
                    "CREATE TABLE IF NOT EXISTS OrmUsers (" +
                    "  Id        INTEGER PRIMARY KEY AUTOINCREMENT," +
                    "  Name      TEXT    NOT NULL," +
                    "  Age       INTEGER NOT NULL," +
                    "  Email     TEXT    NOT NULL UNIQUE," +
                    "  CreatedAt TEXT    NOT NULL" +
                    ");";
                create.ExecuteNonQuery();
            }

            Database db = new Database(connection);

            // ---------- 新增：Insert 自动回填自增主键 ----------
            OrmUser alice = new OrmUser
            {
                DisplayName = "爱丽丝",
                Age = 28,
                Email = "alice@example.com",
                CreatedAt = new DateTime(2026, 12, 3, 22, 30, 0)
            };
            object newId = db.Insert(alice);
            Console.WriteLine("Insert 返回新 Id = " + newId + "，实体 Id 已回填 = " + alice.Id);
            Program.Check(alice.Id > 0 && Convert.ToInt64(newId) == alice.Id, "ORM 新增应回填自增 Id");

            db.Insert(new OrmUser { DisplayName = "鲍勃", Age = 35, Email = "bob@example.com", CreatedAt = DateTime.Now });
            db.Insert(new OrmUser { DisplayName = "卡罗尔", Age = 22, Email = "carol@example.com", CreatedAt = DateTime.Now });

            // ---------- 查询：Fetch / Query / Single / SingleOrDefault / Exists ----------
            List<OrmUser> all = db.Fetch<OrmUser>("SELECT * FROM OrmUsers ORDER BY Id");
            Console.WriteLine("Fetch 全部用户 " + all.Count + " 条，第一条：" + all[0].Summary);
            Program.Check(all.Count == 3, "ORM 查询应返回 3 条");

            // 参数用 @0、@1 占位，框架负责绑定，同样防注入。
            List<OrmUser> adults = db.Fetch<OrmUser>("SELECT * FROM OrmUsers WHERE Age >= @0 ORDER BY Age", 25);
            Program.Check(adults.Count == 2, "ORM 条件查询应返回 2 条");

            OrmUser byId = db.Single<OrmUser>(alice.Id);
            Console.WriteLine("按主键取回：" + byId.DisplayName + "，创建时间 " + byId.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"));
            Program.Check(byId.DisplayName == "爱丽丝", "ORM 按主键查询应取回爱丽丝");
            Program.Check(byId.CreatedAt.Year == 2026 && byId.CreatedAt.Month == 12 && byId.CreatedAt.Day == 3
                && byId.CreatedAt.Hour == 22 && byId.CreatedAt.Minute == 30, "ORM 的 DateTime 应无损往返");

            OrmUser nobody = db.SingleOrDefault<OrmUser>(999999);
            Program.Check(nobody == null, "ORM 查不存在的主键应返回 null");
            Program.Check(db.Exists<OrmUser>(alice.Id), "ORM Exists 应判定爱丽丝存在");

            // ---------- 修改：Update 全字段与指定列 ----------
            alice.Age = 29;
            int updated = db.Update(alice);
            Program.Check(updated == 1 && db.Single<OrmUser>(alice.Id).Age == 29, "ORM 修改应生效");

            // 指定列更新：内存里改了名字和年龄，只更新 Age 列，库中名字应保持不变。
            alice.DisplayName = "爱丽丝（改名）";
            alice.Age = 30;
            db.Update(alice, new List<string> { "Age" });
            OrmUser afterPartial = db.Single<OrmUser>(alice.Id);
            Console.WriteLine("指定列更新后：年龄 = " + afterPartial.Age + "，名字 = " + afterPartial.DisplayName);
            Program.Check(afterPartial.Age == 30 && afterPartial.DisplayName == "爱丽丝", "ORM 指定列更新不应触及其他列");

            // ---------- 分页：Page 一次返回数据与分页信息 ----------
            for (int i = 4; i <= 12; i++)
            {
                db.Insert(new OrmUser
                {
                    DisplayName = "用户" + i,
                    Age = 20 + i,
                    Email = "user" + i + "@example.com",
                    CreatedAt = DateTime.Now
                });
            }
            Page<OrmUser> page2 = db.Page<OrmUser>(2, 5, "SELECT * FROM OrmUsers ORDER BY Id");
            Console.WriteLine("第 2 页取回 " + page2.Items.Count + " 条，总条数 " + page2.TotalItems + "，总页数 " + page2.TotalPages);
            Program.Check(page2.Items.Count == 5 && page2.TotalItems == 12 && page2.TotalPages == 3, "ORM 分页信息应正确");

            // ---------- 动态条件：Sql.Builder 拼 SQL，参数仍自动绑定 ----------
            Sql sql = Sql.Builder
                .Append("SELECT * FROM OrmUsers")
                .Where("Age >= @0", 30)
                .Where("Email LIKE @0", "%@example.com")
                .Append("ORDER BY Age");
            List<OrmUser> filtered = db.Fetch<OrmUser>(sql);
            Console.WriteLine("Sql.Builder 动态条件查到 " + filtered.Count + " 条");
            Program.Check(filtered.Count > 0, "ORM 动态条件查询应有结果");
            foreach (OrmUser u in filtered)
            {
                Program.Check(u.Age >= 30, "ORM 动态条件结果应满足年龄条件");
            }

            // ---------- 计算列：ResultColumn 承接 SELECT 里的表达式别名 ----------
            List<OrmUser> grouped = db.Fetch<OrmUser>(
                "SELECT *, CASE WHEN Age >= 30 THEN '中年' ELSE '青年' END AS AgeGroup FROM OrmUsers ORDER BY Id");
            bool sawMiddle = false;
            bool sawYoung = false;
            foreach (OrmUser u in grouped)
            {
                if (u.AgeGroup == "中年") sawMiddle = true;
                if (u.AgeGroup == "青年") sawYoung = true;
            }
            Console.WriteLine("计算列 AgeGroup 已填充（中年/青年均出现）：" + (sawMiddle && sawYoung));
            Program.Check(sawMiddle && sawYoung, "ORM 计算列应被填充");

            // ---------- 批量新增：事务内循环 Insert，与原生 ADO.NET 对照 ----------
            Stopwatch stopwatch = Stopwatch.StartNew();
            using (ITransaction tx = db.GetTransaction())
            {
                for (int i = 1; i <= 1000; i++)
                {
                    db.Insert(new OrmUser
                    {
                        DisplayName = "批量用户" + i,
                        Age = 18 + (i % 50),
                        Email = "ormbatch" + i + "@example.com",
                        CreatedAt = DateTime.Now
                    });
                }
                tx.Complete();
            }
            stopwatch.Stop();
            long totalAfterBatch = db.ExecuteScalar<long>("SELECT COUNT(*) FROM OrmUsers");
            Console.WriteLine("ORM 事务批量插入 1000 条，耗时 " + stopwatch.ElapsedMilliseconds
                + " 毫秒（对照演示 3 原生 ADO.NET 的 14 毫秒，ORM 多出的开销在映射与 SQL 生成）");
            Program.Check(totalAfterBatch == 1012, "ORM 批量插入后总行数应为 1012");

            // ---------- 批量修改与删除：Execute 跑原生 SQL ----------
            int aged = db.Execute("UPDATE OrmUsers SET Age = Age + 1 WHERE Age < @0", 30);
            Console.WriteLine("批量修改影响 " + aged + " 行");
            Program.Check(aged > 0, "ORM 批量修改应有受影响行");

            // 参数为集合时，PetaPoco 自动展开 IN 列表。
            int deletedByIn = db.Execute("DELETE FROM OrmUsers WHERE Email IN (@0)",
                new List<string> { "ormbatch1@example.com", "ormbatch2@example.com" });
            Program.Check(deletedByIn == 2, "ORM 的 IN 列表删除应删 2 行");

            int deletedBatch = db.Delete<OrmUser>("WHERE Name LIKE @0", "批量用户%");
            long totalFinal = db.ExecuteScalar<long>("SELECT COUNT(*) FROM OrmUsers");
            Console.WriteLine("按条件批量删除 " + deletedBatch + " 行，最终总行数 " + totalFinal);
            Program.Check(totalFinal == 12, "ORM 批量删除后应回到 12 行");

            // ---------- 删除单条 ----------
            OrmUser carol = db.Single<OrmUser>("SELECT * FROM OrmUsers WHERE Email = @0", "carol@example.com");
            int deletedOne = db.Delete(carol);
            Program.Check(deletedOne == 1 && db.SingleOrDefault<OrmUser>(carol.Id) == null, "ORM 单条删除应生效");

            Console.WriteLine("对照结论：同样的增删改查，ORM 版省去了命令创建、参数绑定、结果集逐列赋值三类样板代码；");
            Console.WriteLine("代价是每行多一层映射开销（见批量耗时对照）。SQL 仍由程序员书写，复杂查询不受框架束缚。");
        }
    }
}
