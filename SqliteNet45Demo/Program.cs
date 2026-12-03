using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace SqliteNet45Demo
{
    /// <summary>
    /// SQLite 演示程序入口。
    ///
    /// 运行环境要求：
    ///   - .NET Framework 4.5（Windows 7 SP1 及以上均可安装）；
    ///   - 程序同目录下必须保留 x86、x64 两个子文件夹（内含 SQLite.Interop.dll），
    ///     详见 README 的「部署与分发注意事项」。
    ///
    /// 演示流程（每一步都带自检，全部通过时进程退出码为 0）：
    ///   基础段 1~11：建表、单条/批量新增、查询（全部/条件/分页/聚合）、
    ///   单条/批量修改、单条/批量删除、事务回滚、参数化防注入、清理；
    ///   进阶段 12~22（见 AdvancedDemos）：数据类型、主键与自增、索引、
    ///   ORM 段 23（见 OrmDemos）：PetaPoco 微型 ORM 的增删改查、分页与批量。
    ///   外键与约束、视图、触发器、内置函数、自定义函数、CTE 与窗口函数、
    ///   字符串与编码、收尾检查。
    /// 全程从 0 开始：删旧库 -> 打开连接自动建库文件 -> 建表 -> 一路操作到底。
    /// </summary>
    internal static class Program
    {
        // 自检失败计数：每项检查失败都会累加并打印 [失败]，
        // Main 结束时据此决定退出码，方便脚本化验证。
        private static int _failedChecks;

        private static int Main(string[] args)
        {
            // 控制台输出使用 UTF-8，避免中文在部分终端里乱码。
            Console.OutputEncoding = Encoding.UTF8;

            // 数据库文件放在程序所在目录，文件名固定，便于重复运行观察。
            string databasePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "demo.db");

            // 每次演示从干净状态开始：先删旧库（含 WAL 模式的 -wal / -shm 附属文件）。
            DeleteDatabaseFiles(databasePath);

            Console.WriteLine("==================================================");
            Console.WriteLine(" SQLite 演示程序（C# 5.0 / .NET Framework 4.5）");
            Console.WriteLine(" 数据库文件：{0}", databasePath);
            Console.WriteLine("==================================================");

            try
            {
                using (UserRepository repository = new UserRepository(databasePath))
                {
                    DemoCreateTable(repository);
                    User zhangSan = DemoInsertSingle(repository);
                    DemoInsertBatch(repository);
                    DemoQueries(repository);
                    DemoUpdateSingle(repository, zhangSan);
                    DemoUpdateBatch(repository);
                    DemoDeleteSingle(repository);
                    DemoDeleteBatch(repository);
                    DemoTransactionRollback(repository);
                    DemoSqlInjectionDefense(repository);
                    DemoCleanup(repository);
                }

                // 进阶段（12~22）：数据类型、索引、视图、触发器、函数、编码等，
                // 使用独立连接在同一数据库文件上继续演示。
                AdvancedDemos.RunAll(databasePath);
                OrmDemos.RunAll(databasePath);
            }
            catch (Exception ex)
            {
                // 演示中任何未预期异常都打印完整信息并以非零码退出，
                // 不吞异常、不用空 catch 掩盖问题。
                Console.WriteLine("[异常] {0}", ex);
                return 1;
            }

            Console.WriteLine();
            Console.WriteLine("==================================================");
            if (_failedChecks == 0)
            {
                Console.WriteLine(" 全部演示自检通过。");
                Console.WriteLine("==================================================");
                return 0;
            }
            Console.WriteLine(" 自检失败 {0} 项，请查看上方 [失败] 行。", _failedChecks);
            Console.WriteLine("==================================================");
            return 1;
        }

        // ---------------------------------------------------------------
        // 演示 1：建表
        // ---------------------------------------------------------------
        private static void DemoCreateTable(UserRepository repository)
        {
            PrintSection("演示 1：创建表 Users（Id 自增主键，Email 唯一约束）");
            repository.CreateTableIfNotExists();
            // 重复调用不应报错（IF NOT EXISTS），验证幂等性。
            repository.CreateTableIfNotExists();
            Check(repository.Count() == 0, "建表后初始行数应为 0");
        }

        // ---------------------------------------------------------------
        // 演示 2：单条新增
        // ---------------------------------------------------------------
        private static User DemoInsertSingle(UserRepository repository)
        {
            PrintSection("演示 2：新增单条记录，并回填自增 Id");

            User zhangSan = new User { Name = "张三", Age = 28, Email = "zhangsan@example.com" };
            int affected = repository.Insert(zhangSan);
            Console.WriteLine("  插入结果：受影响 {0} 行，生成 Id = {1}", affected, zhangSan.Id);
            Check(affected == 1 && zhangSan.Id > 0, "单条新增应成功且回填 Id");

            User loaded = repository.GetById(zhangSan.Id);
            Check(loaded != null && loaded.Name == "张三" && loaded.Age == 28,
                "按 Id 查回的记录应与插入内容一致");
            Console.WriteLine("  查回记录：{0}", loaded);

            User notExist = repository.GetById(999999);
            Check(notExist == null, "查询不存在的 Id 应返回 null");

            return zhangSan;
        }

        // ---------------------------------------------------------------
        // 演示 3：批量新增（事务）
        // ---------------------------------------------------------------
        private static void DemoInsertBatch(UserRepository repository)
        {
            PrintSection("演示 3：批量新增 1000 条（单事务 + 命令复用）");

            List<User> users = new List<User>();
            for (int i = 1; i <= 1000; i++)
            {
                users.Add(new User
                {
                    Name = "用户" + i.ToString("D4"),
                    Age = 18 + (i % 50),                 // 年龄在 18~67 之间循环
                    Email = string.Format("user{0}@example.com", i)
                });
            }

            Stopwatch stopwatch = Stopwatch.StartNew();
            int inserted = repository.InsertBatch(users);
            stopwatch.Stop();

            Console.WriteLine("  批量插入 {0} 条，耗时 {1} 毫秒", inserted, stopwatch.ElapsedMilliseconds);
            Check(inserted == 1000, "批量新增应插入 1000 条");
            Check(repository.Count() == 1001, "总行数应为 1001（张三 + 1000）");
        }

        // ---------------------------------------------------------------
        // 演示 4：各类查询
        // ---------------------------------------------------------------
        private static void DemoQueries(UserRepository repository)
        {
            PrintSection("演示 4：查询（条件查询 / 分页查询 / 聚合统计）");

            // 4.1 条件查询：年龄 20~30 且姓名含「用户001」的记录。
            List<User> filtered = repository.QueryByAgeAndName(20, 30, "用户001");
            Console.WriteLine("  条件查询（年龄 20~30、姓名含「用户001」）：命中 {0} 条", filtered.Count);
            foreach (User user in filtered)
            {
                Console.WriteLine("    {0}", user);
                Check(user.Age >= 20 && user.Age <= 30 && user.Name.Contains("用户001"),
                    "条件查询结果应全部满足条件");
            }

            // 4.2 分页查询：第 2 页，每页 5 条。
            int totalCount;
            List<User> page2 = repository.QueryPaged(2, 5, out totalCount);
            Console.WriteLine("  分页查询：第 2 页取到 {0} 条，总行数 {1}", page2.Count, totalCount);
            Check(page2.Count == 5 && totalCount == 1001, "分页查询条数与总数应正确");
            Check(page2[0].Id == 6, "第 2 页第一条应为 Id=6（每页 5 条、按 Id 升序）");

            // 4.3 聚合统计。
            int count;
            double averageAge;
            int maxAge;
            int minAge;
            repository.GetStatistics(out count, out averageAge, out maxAge, out minAge);
            Console.WriteLine("  聚合统计：总人数 {0}，平均年龄 {1:F2}，最大 {2}，最小 {3}",
                count, averageAge, maxAge, minAge);
            Check(count == 1001 && minAge == 18 && maxAge == 67, "聚合统计结果应与数据构造一致");
        }

        // ---------------------------------------------------------------
        // 演示 5：单条修改
        // ---------------------------------------------------------------
        private static void DemoUpdateSingle(UserRepository repository, User zhangSan)
        {
            PrintSection("演示 5：按 Id 修改单条记录");

            zhangSan.Age = 29;
            zhangSan.Email = "zhangsan_new@example.com";
            int affected = repository.Update(zhangSan);
            Console.WriteLine("  修改结果：受影响 {0} 行", affected);
            Check(affected == 1, "修改存在的 Id 应影响 1 行");

            User loaded = repository.GetById(zhangSan.Id);
            Check(loaded.Age == 29 && loaded.Email == "zhangsan_new@example.com",
                "修改后查回应为新值");

            User ghost = new User { Id = 999999, Name = "不存在", Age = 1, Email = "ghost@example.com" };
            Check(repository.Update(ghost) == 0, "修改不存在的 Id 应影响 0 行");
        }

        // ---------------------------------------------------------------
        // 演示 6：批量修改
        // ---------------------------------------------------------------
        private static void DemoUpdateBatch(UserRepository repository)
        {
            PrintSection("演示 6：批量修改（一条语句整批 + 事务内逐条不同值）");

            // 6.1 一条 UPDATE 整批：30 岁以下全部加 1 岁。
            int before = repository.QueryByAgeAndName(0, 29, null).Count;
            int affected = repository.IncreaseAgeForUsersYoungerThan(30);
            Console.WriteLine("  30 岁以下加 1 岁：受影响 {0} 行（改前 30 岁以下共 {1} 人）", affected, before);
            Check(affected == before, "整批修改行数应与改前统计一致");

            // 6.2 事务内逐条不同值：把 Id=2、3、4 的年龄分别改成 40、41、42。
            Dictionary<long, int> changes = new Dictionary<long, int>();
            changes[2] = 40;
            changes[3] = 41;
            changes[4] = 42;
            int updated = repository.UpdateAgesBatch(changes);
            Console.WriteLine("  逐条批量改年龄：受影响 {0} 行", updated);
            Check(updated == 3, "逐条批量修改应影响 3 行");
            Check(repository.GetById(3).Age == 41, "Id=3 的年龄应已改为 41");
        }

        // ---------------------------------------------------------------
        // 演示 7：单条删除
        // ---------------------------------------------------------------
        private static void DemoDeleteSingle(UserRepository repository)
        {
            PrintSection("演示 7：按 Id 删除单条记录");

            int affected = repository.DeleteById(2);
            Console.WriteLine("  删除 Id=2：受影响 {0} 行", affected);
            Check(affected == 1, "删除存在的 Id 应影响 1 行");
            Check(repository.GetById(2) == null, "删除后按 Id 应查不到");
            Check(repository.DeleteById(2) == 0, "重复删除同一 Id 应影响 0 行");
        }

        // ---------------------------------------------------------------
        // 演示 8：批量删除
        // ---------------------------------------------------------------
        private static void DemoDeleteBatch(UserRepository repository)
        {
            PrintSection("演示 8：按 Id 列表批量删除（IN + 逐个参数占位符）");

            int countBefore = repository.Count();
            List<long> ids = new List<long> { 3, 4, 5, 6, 7 };
            int affected = repository.DeleteBatch(ids);
            Console.WriteLine("  批量删除 5 个 Id：受影响 {0} 行（总数 {1} -> {2}）",
                affected, countBefore, repository.Count());
            Check(affected == 5, "批量删除应影响 5 行");
            Check(repository.Count() == countBefore - 5, "删除后总数应减少 5");
            Check(repository.DeleteBatch(new List<long>()) == 0, "空列表批量删除应影响 0 行且不报错");
        }

        // ---------------------------------------------------------------
        // 演示 9：事务回滚
        // ---------------------------------------------------------------
        private static void DemoTransactionRollback(UserRepository repository)
        {
            PrintSection("演示 9：事务回滚（第二条触发唯一约束，整批撤销）");

            int countBefore = repository.Count();
            User first = new User { Name = "回滚测试甲", Age = 33, Email = "rollback_a@example.com" };

            bool constraintHit = false;
            try
            {
                // 第二条使用张三已改的新邮箱，必然触发 UNIQUE 约束。
                repository.InsertTwoWithSecondDuplicatingEmail(first, "zhangsan_new@example.com");
            }
            catch (SQLiteException ex)
            {
                constraintHit = true;
                Console.WriteLine("  捕获到约束异常（预期内）：{0}", ex.Message);
            }

            Check(constraintHit, "重复邮箱应触发 UNIQUE 约束异常");
            Check(repository.Count() == countBefore,
                "回滚后总行数应不变（第一条插入也应被撤销）");
            Check(repository.QueryByAgeAndName(0, 200, "回滚测试甲").Count == 0,
                "回滚后不应查到「回滚测试甲」");
        }

        // ---------------------------------------------------------------
        // 演示 10：参数化防注入
        // ---------------------------------------------------------------
        private static void DemoSqlInjectionDefense(UserRepository repository)
        {
            PrintSection("演示 10：参数化查询防注入（恶意字符串只被当作数据）");

            // 经典注入载荷：若把姓名直接拼进 SQL，这条语句会删表；
            // 参数化绑定下它只是一段普通文本。
            string payload = "Robert'); DROP TABLE Users;--";
            User attacker = new User { Name = payload, Age = 20, Email = "bobby@example.com" };
            repository.Insert(attacker);

            User loaded = repository.GetById(attacker.Id);
            Console.WriteLine("  注入载荷已作为普通姓名存入：{0}", loaded.Name);
            Check(loaded.Name == payload, "恶意字符串应原样存为数据");
            Check(repository.Count() > 0, "Users 表应完好（未被 DROP）");

            // 用载荷做 LIKE 查询同样安全：查到的是这条记录本身。
            List<User> found = repository.QueryByAgeAndName(0, 200, "DROP TABLE");
            Check(found.Count == 1 && found[0].Id == attacker.Id,
                "按载荷片段查询应只命中该记录");
        }

        // ---------------------------------------------------------------
        // 演示 11：清理与收尾
        // ---------------------------------------------------------------
        private static void DemoCleanup(UserRepository repository)
        {
            PrintSection("演示 11：清空数据并 VACUUM 回收空间");

            repository.ClearAllAndVacuum();
            Check(repository.Count() == 0, "清空后行数应为 0");
            Console.WriteLine("  已清空 Users 表并执行 VACUUM。");
            Console.WriteLine("  提示：演示结束后 demo.db 仍保留在程序目录，可用任意 SQLite 工具打开查看表结构。");
        }

        // ---------------------------------------------------------------
        // 辅助方法
        // ---------------------------------------------------------------

        internal static void PrintSection(string title)
        {
            Console.WriteLine();
            Console.WriteLine(title);
            Console.WriteLine(new string('-', 50));
        }

        /// <summary>自检断言：通过打印 [通过]，失败打印 [失败] 并累加失败计数。</summary>
        internal static void Check(bool condition, string description)
        {
            if (condition)
            {
                Console.WriteLine("  [通过] {0}", description);
            }
            else
            {
                _failedChecks++;
                Console.WriteLine("  [失败] {0}", description);
            }
        }

        /// <summary>
        /// 删除数据库主文件及 WAL 模式的附属文件（-wal、-shm），
        /// 保证每次演示都从空库开始。
        /// </summary>
        private static void DeleteDatabaseFiles(string databasePath)
        {
            string[] suffixes = new string[] { "", "-wal", "-shm", "-journal" };
            foreach (string suffix in suffixes)
            {
                string path = databasePath + suffix;
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
