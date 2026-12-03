using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Text;

namespace SqliteNet45Demo
{
    /// <summary>
    /// 进阶演示（第 12~22 段）：数据类型、主键与自增、索引、外键与约束、
    /// 视图、触发器、内置函数、自定义函数、CTE 与窗口函数、字符串与编码。
    ///
    /// 本类与 Program 的基础演示共用同一个数据库文件，但使用独立连接，
    /// 每段演示自建所需的表，互不依赖，可单独阅读。
    /// 所有演示均带自检断言，失败会打印 [失败] 并使进程以非零码退出。
    /// </summary>
    internal static class AdvancedDemos
    {
        private static SQLiteConnection _connection;

        /// <summary>依次运行全部进阶演示段。</summary>
        public static void RunAll(string databasePath)
        {
            SQLiteConnectionStringBuilder builder = new SQLiteConnectionStringBuilder();
            builder.DataSource = databasePath;
            builder.Version = 3;
            builder.JournalMode = SQLiteJournalModeEnum.Wal;
            builder.ForeignKeys = true;

            using (_connection = new SQLiteConnection(builder.ToString()))
            {
                _connection.Open();

                // 先报出引擎版本：窗口函数、RETURNING 等特性都与版本有关，
                // 演示中会按版本核对可用性，而不是假设。
                string version = ScalarString("SELECT sqlite_version();");
                Console.WriteLine();
                Console.WriteLine("SQLite 引擎版本：{0}（窗口函数需 3.25+，RETURNING 需 3.35+）", version);

                Demo12DataTypes();
                Demo13PrimaryKeys();
                Demo14Indexes();
                Demo15ForeignKeysAndConstraints();
                Demo16Views();
                Demo17Triggers();
                Demo18BuiltinFunctions();
                Demo19CustomFunctions();
                Demo20CteAndWindowFunctions();
                Demo21StringEncoding(databasePath);
                Demo22FinalChecks(databasePath);
            }
        }

        // ---------------------------------------------------------------
        // 演示 12：数据类型与类型亲和性
        //
        // SQLite 只有五种存储类：NULL、INTEGER、REAL、TEXT、BLOB。
        // 列声明的类型只决定「亲和性」（Affinity）：写入时引擎尽量把值
        // 转换成该亲和性对应的存储类，转不了就原样存（灵活类型）。
        // 这与 MySQL/SQL Server 的强类型列完全不同，是最容易踩坑的一点。
        // ---------------------------------------------------------------
        private static void Demo12DataTypes()
        {
            Program.PrintSection("演示 12：数据类型（五种存储类 + 类型亲和性 + 日期三种存法）");

            Exec("DROP TABLE IF EXISTS TypeDemo;");
            Exec(
                "CREATE TABLE TypeDemo (" +
                "    Id         INTEGER PRIMARY KEY," +
                "    IntCol     INTEGER," +          // 整数
                "    RealCol    REAL," +             // 浮点数（IEEE 754 双精度）
                "    TextCol    TEXT," +             // 文本（UTF-8 存储）
                "    BlobCol    BLOB," +             // 二进制大对象，原样存取
                "    NumericCol NUMERIC," +          // NUMERIC 亲和性：能转整数转整数，否则浮点
                "    BoolCol    INTEGER," +          // SQLite 无布尔类型，惯例用 0/1 整数
                "    MoneyCents INTEGER" +          // 金额惯例：以「分」为单位存整数，避免浮点误差
                ");");

            // 准备 0~255 共 256 字节的 BLOB，存取后逐字节校验。
            byte[] blob = new byte[256];
            for (int i = 0; i < blob.Length; i++)
            {
                blob[i] = (byte)i;
            }

            using (SQLiteCommand command = new SQLiteCommand(
                "INSERT INTO TypeDemo(IntCol, RealCol, TextCol, BlobCol, NumericCol, BoolCol, MoneyCents)" +
                " VALUES(@Int, @Real, @Text, @Blob, @Numeric, @Bool, @Money);", _connection))
            {
                command.Parameters.AddWithValue("@Int", 42);
                command.Parameters.AddWithValue("@Real", 3.14159265358979);
                command.Parameters.AddWithValue("@Text", "中文与 ASCII 混合文本");
                command.Parameters.AddWithValue("@Blob", blob);
                command.Parameters.AddWithValue("@Numeric", "123.50"); // 故意以字符串传入，看亲和性转换
                command.Parameters.AddWithValue("@Bool", true);        // .NET bool 由提供程序转为 1
                command.Parameters.AddWithValue("@Money", 1999);       // 19.99 元 = 1999 分
                command.ExecuteNonQuery();
            }

            // typeof() 返回值实际的存储类，是观察亲和性转换的直接工具。
            string types = ScalarString(
                "SELECT typeof(IntCol) || '/' || typeof(RealCol) || '/' || typeof(TextCol) || '/' ||" +
                " typeof(BlobCol) || '/' || typeof(NumericCol) || '/' || typeof(BoolCol) FROM TypeDemo;");
            Console.WriteLine("  各列实际存储类：{0}", types);
            Program.Check(types == "integer/real/text/blob/real/integer",
                "存储类应为 integer/real/text/blob/real/integer（NUMERIC 把 '123.50' 转为浮点）");

            // BLOB 往返校验：逐字节一致。
            using (SQLiteCommand command = new SQLiteCommand("SELECT BlobCol FROM TypeDemo;", _connection))
            {
                byte[] loaded = (byte[])command.ExecuteScalar();
                bool same = loaded.Length == blob.Length;
                for (int i = 0; same && i < blob.Length; i++)
                {
                    same = loaded[i] == blob[i];
                }
                Program.Check(same, "BLOB 256 字节存取应逐字节一致");
            }

            // 亲和性的「转不了就原样存」：往 INTEGER 列插非数字文本。
            Exec("DROP TABLE IF EXISTS AffinityDemo;");
            Exec("CREATE TABLE AffinityDemo(I INTEGER, T TEXT, N NUMERIC);");
            Exec("INSERT INTO AffinityDemo VALUES('123', 123, '123.0');");
            Exec("INSERT INTO AffinityDemo VALUES('abc', 456, 'abc');");
            string row1 = ScalarString("SELECT typeof(I) || '/' || typeof(T) || '/' || typeof(N) FROM AffinityDemo WHERE rowid = 1;");
            string row2 = ScalarString("SELECT typeof(I) || '/' || typeof(T) || '/' || typeof(N) FROM AffinityDemo WHERE rowid = 2;");
            Console.WriteLine("  亲和性第 1 行：{0}（'123'->整数，123->文本，'123.0'->整数）", row1);
            Console.WriteLine("  亲和性第 2 行：{0}（'abc' 转不了，原样存文本）", row2);
            Program.Check(row1 == "integer/text/integer", "亲和性转换第 1 行应为 integer/text/integer");
            Program.Check(row2 == "text/text/text", "亲和性转换第 2 行应为 text/text/text");

            // NULL 与空字符串是两回事：typeof 分别为 null 与 text。
            Exec("INSERT INTO AffinityDemo VALUES(NULL, '', NULL);");
            string row3 = ScalarString("SELECT typeof(I) || '/' || typeof(T) FROM AffinityDemo WHERE rowid = 3;");
            Program.Check(row3 == "null/text", "NULL 与空字符串的存储类应分别为 null 与 text");

            // REAL 是二进制浮点：0.1+0.2 不等于 0.3，金额切勿用 REAL 存。
            double sum = ScalarDouble("SELECT 0.1 + 0.2;");
            Console.WriteLine("  SELECT 0.1 + 0.2 = {0:R}（浮点误差，金额应存整数分）", sum);
            Program.Check(sum != 0.3, "0.1+0.2 应不等于 0.3（演示浮点误差）");

            // 日期时间三种存法：TEXT（可读）、INTEGER（Unix 时间戳）、REAL（儒略日）。
            // 三者可互转，选哪种取决于可读性与计算需求；同一库内应统一一种。
            Exec("DROP TABLE IF EXISTS DateDemo;");
            Exec("CREATE TABLE DateDemo(AsText TEXT, AsInt INTEGER, AsReal REAL);");
            Exec("INSERT INTO DateDemo VALUES('2026-12-03 21:00:00', strftime('%s','2026-12-03 21:00:00'), julianday('2026-12-03 21:00:00'));");
            string backToText = ScalarString(
                "SELECT datetime(AsInt, 'unixepoch') || '|' || datetime(AsReal) FROM DateDemo;");
            Console.WriteLine("  同一时刻三种存法互转回文本：{0}", backToText);
            Program.Check(backToText == "2026-12-03 21:00:00|2026-12-03 21:00:00",
                "INTEGER 时间戳与 REAL 儒略日应能转回同一文本时刻");
        }

        // ---------------------------------------------------------------
        // 演示 13：主键与自增键
        //
        // INTEGER PRIMARY KEY 是 rowid 的别名，插入时自动取 max(rowid)+1，
        // 删除最大行后新行会复用该值；加 AUTOINCREMENT 后改用
        // sqlite_sequence 表记录历史最大值，永不复用（代价是略慢）。
        // 一般业务用前者即可，需要「Id 永不重复出现」时才用后者。
        // ---------------------------------------------------------------
        private static void Demo13PrimaryKeys()
        {
            Program.PrintSection("演示 13：主键与自增键（INTEGER PRIMARY KEY 与 AUTOINCREMENT 的区别）");

            Exec("DROP TABLE IF EXISTS PkPlain;");
            Exec("DROP TABLE IF EXISTS PkAuto;");
            Exec("CREATE TABLE PkPlain(Id INTEGER PRIMARY KEY, V TEXT);");
            Exec("CREATE TABLE PkAuto(Id INTEGER PRIMARY KEY AUTOINCREMENT, V TEXT);");

            for (int i = 0; i < 3; i++)
            {
                Exec("INSERT INTO PkPlain(V) VALUES('x');");
                Exec("INSERT INTO PkAuto(V) VALUES('x');");
            }
            Exec("DELETE FROM PkPlain WHERE Id = 3;");
            Exec("DELETE FROM PkAuto WHERE Id = 3;");
            Exec("INSERT INTO PkPlain(V) VALUES('y');");
            Exec("INSERT INTO PkAuto(V) VALUES('y');");

            long plainId = ScalarLong("SELECT MAX(Id) FROM PkPlain;");
            long autoId = ScalarLong("SELECT MAX(Id) FROM PkAuto;");
            Console.WriteLine("  删掉 Id=3 后再插入：普通主键新 Id = {0}（复用），AUTOINCREMENT 新 Id = {1}（不复用）",
                plainId, autoId);
            Program.Check(plainId == 3, "普通 INTEGER PRIMARY KEY 应复用被删的最大 Id");
            Program.Check(autoId == 4, "AUTOINCREMENT 应生成 4 而不复用 3");

            long seq = ScalarLong("SELECT seq FROM sqlite_sequence WHERE name = 'PkAuto';");
            Program.Check(seq == 4, "sqlite_sequence 应记录 PkAuto 的历史最大值为 4");

            // 复合主键：两列组合唯一，适合订单明细这类关联表。
            Exec("DROP TABLE IF EXISTS OrderItems;");
            Exec("CREATE TABLE OrderItems(OrderId INTEGER, ProductId INTEGER, Qty INTEGER," +
                 " PRIMARY KEY(OrderId, ProductId));");
            Exec("INSERT INTO OrderItems VALUES(1, 100, 2);");
            bool duplicateRejected = false;
            try
            {
                Exec("INSERT INTO OrderItems VALUES(1, 100, 5);");
            }
            catch (SQLiteException)
            {
                duplicateRejected = true;
            }
            Program.Check(duplicateRejected, "复合主键重复组合应被拒绝");

            // RETURNING 子句（3.35+）：插入的同时直接拿到生成的 Id，
            // 省去再查 last_insert_rowid()。
            long returningId = ScalarLong("INSERT INTO PkAuto(V) VALUES('z') RETURNING Id;");
            Console.WriteLine("  RETURNING 直接返回新 Id = {0}", returningId);
            Program.Check(returningId == 5, "RETURNING 应返回新生成的 Id=5");

            // WITHOUT ROWID 表：以主键本身组织存储，无 rowid 概念，
            // 适合主键为文本且按主键查询为主的表；SELECT rowid 会报错。
            Exec("DROP TABLE IF EXISTS WrDemo;");
            Exec("CREATE TABLE WrDemo(K TEXT PRIMARY KEY, V TEXT) WITHOUT ROWID;");
            Exec("INSERT INTO WrDemo VALUES('键1', '值1');");
            Program.Check(ScalarString("SELECT V FROM WrDemo WHERE K = '键1';") == "值1",
                "WITHOUT ROWID 表应可正常按主键查询");
            bool rowidRejected = false;
            try
            {
                ScalarLong("SELECT rowid FROM WrDemo;");
            }
            catch (SQLiteException)
            {
                rowidRejected = true;
            }
            Program.Check(rowidRejected, "WITHOUT ROWID 表查询 rowid 应报错");
        }

        // ---------------------------------------------------------------
        // 演示 14：索引
        //
        // 索引是按列值排序的辅助结构（B 树），让等值/范围查询从
        // 全表扫描（SCAN）变成索引查找（SEARCH）。代价是占空间、
        // 写入变慢。EXPLAIN QUERY PLAN 可直接看到查询走的路径。
        // ---------------------------------------------------------------
        private static void Demo14Indexes()
        {
            Program.PrintSection("演示 14：索引（单列/复合/部分/表达式 + EXPLAIN QUERY PLAN 对比）");

            Exec("DROP TABLE IF EXISTS BigDemo;");
            Exec("CREATE TABLE BigDemo(Id INTEGER PRIMARY KEY, Code TEXT, Category INTEGER, Amount REAL);");

            // 批量灌入 20000 行，让执行计划差异有实际意义。
            using (SQLiteTransaction transaction = _connection.BeginTransaction())
            using (SQLiteCommand command = new SQLiteCommand(
                "INSERT INTO BigDemo(Code, Category, Amount) VALUES(@Code, @Category, @Amount);",
                _connection, transaction))
            {
                SQLiteParameter pCode = command.Parameters.Add("@Code", System.Data.DbType.String);
                SQLiteParameter pCategory = command.Parameters.Add("@Category", System.Data.DbType.Int32);
                SQLiteParameter pAmount = command.Parameters.Add("@Amount", System.Data.DbType.Double);
                for (int i = 1; i <= 20000; i++)
                {
                    pCode.Value = "X" + i.ToString("D5");
                    pCategory.Value = i % 10;
                    pAmount.Value = i * 0.5;
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }

            string planBefore = ExplainPlan("SELECT * FROM BigDemo WHERE Code = 'X12345';");
            Console.WriteLine("  建索引前按 Code 查询：{0}", planBefore);
            Program.Check(planBefore.Contains("SCAN"), "无索引时应为全表扫描 SCAN");

            Exec("CREATE INDEX IX_BigDemo_Code ON BigDemo(Code);");
            string planAfter = ExplainPlan("SELECT * FROM BigDemo WHERE Code = 'X12345';");
            Console.WriteLine("  建索引后按 Code 查询：{0}", planAfter);
            Program.Check(planAfter.Contains("SEARCH") && planAfter.Contains("IX_BigDemo_Code"),
                "建索引后应为索引查找 SEARCH");

            // 复合索引遵循最左前缀：(Category, Amount) 能加速
            // 「Category= 且 Amount 范围」，但加速不了「只按 Amount」。
            Exec("CREATE INDEX IX_BigDemo_CatAmt ON BigDemo(Category, Amount);");
            string planComposite = ExplainPlan("SELECT * FROM BigDemo WHERE Category = 3 AND Amount > 5000;");
            string planSecondOnly = ExplainPlan("SELECT * FROM BigDemo WHERE Amount > 5000;");
            Console.WriteLine("  复合索引双条件：{0}", planComposite);
            Console.WriteLine("  只查第二列 Amount：{0}", planSecondOnly);
            Program.Check(planComposite.Contains("SEARCH"), "复合索引双条件查询应走 SEARCH");
            Program.Check(planSecondOnly.Contains("SCAN"), "只查复合索引第二列应仍为 SCAN（最左前缀规则）");

            // 部分索引：只为满足条件的行建索引，体积小、维护快。
            // 这里只索引 Amount > 9900 的约 200 行（占全表 1%），
            // 查询 Amount > 9950 时优化器会选用它；ANALYZE 生成的
            // 统计信息能帮助优化器做出正确选择（选择性太低时全表扫描反而更便宜）。
            Exec("CREATE INDEX IX_BigDemo_BigAmount ON BigDemo(Amount) WHERE Amount > 9900;");
            Exec("ANALYZE;");
            string planPartial = ExplainPlan("SELECT * FROM BigDemo WHERE Amount > 9950;");
            Console.WriteLine("  部分索引查询：{0}", planPartial);
            Program.Check(planPartial.Contains("SEARCH"), "命中部分索引条件时应走 SEARCH");

            // 表达式索引：为 upper(Code) 建索引，大小写不敏感查询也能走索引。
            Exec("CREATE INDEX IX_BigDemo_UpperCode ON BigDemo(upper(Code));");
            string planExpr = ExplainPlan("SELECT * FROM BigDemo WHERE upper(Code) = 'X12345';");
            Console.WriteLine("  表达式索引查询：{0}", planExpr);
            Program.Check(planExpr.Contains("SEARCH"), "表达式索引应让 upper(Code) 查询走 SEARCH");

            // 唯一索引：兼作唯一约束，重复值插入会被拒绝。
            Exec("CREATE UNIQUE INDEX UX_BigDemo_Code ON BigDemo(Code);");
            bool uniqueRejected = false;
            try
            {
                Exec("INSERT INTO BigDemo(Code, Category, Amount) VALUES('X00001', 1, 1.0);");
            }
            catch (SQLiteException)
            {
                uniqueRejected = true;
            }
            Program.Check(uniqueRejected, "唯一索引应拒绝重复 Code");

            // PRAGMA index_list 列出表上全部索引。
            int indexCount = 0;
            using (SQLiteCommand command = new SQLiteCommand("PRAGMA index_list(BigDemo);", _connection))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    indexCount++;
                }
            }
            Console.WriteLine("  BigDemo 上现有索引 {0} 个（含主键自动索引外的人工索引）", indexCount);
            Program.Check(indexCount >= 5, "index_list 应列出全部人工索引");
        }

        // ---------------------------------------------------------------
        // 演示 15：外键与约束
        //
        // 外键保证引用完整性（子表引用的父行必须存在），
        // ON DELETE CASCADE 让删父行时自动删子行。
        // 注意：SQLite 外键默认关闭，必须每连接 PRAGMA foreign_keys=ON
        // （本程序连接字符串已开启）。
        // ---------------------------------------------------------------
        private static void Demo15ForeignKeysAndConstraints()
        {
            Program.PrintSection("演示 15：外键与约束（级联删除 / CHECK / DEFAULT）");

            Exec("DROP TABLE IF EXISTS Orders;");
            Exec("DROP TABLE IF EXISTS Customers;");
            Exec("CREATE TABLE Customers(Id INTEGER PRIMARY KEY, Name TEXT NOT NULL);");
            Exec(
                "CREATE TABLE Orders (" +
                "    Id         INTEGER PRIMARY KEY," +
                "    CustomerId INTEGER NOT NULL REFERENCES Customers(Id) ON DELETE CASCADE," +
                "    Amount     REAL    NOT NULL CHECK(Amount >= 0)," +
                "    Status     TEXT    NOT NULL DEFAULT '新建'" +
                ");");

            Exec("INSERT INTO Customers VALUES(1, '客户甲');");
            Exec("INSERT INTO Customers VALUES(2, '客户乙');");
            Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(1, 100.0);");
            Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(1, 200.0);");
            Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(2, 300.0);");

            string status = ScalarString("SELECT Status FROM Orders WHERE Id = 1;");
            Program.Check(status == "新建", "未给 Status 时应填默认值「新建」");

            bool fkRejected = false;
            try
            {
                Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(999, 10.0);");
            }
            catch (SQLiteException)
            {
                fkRejected = true;
            }
            Program.Check(fkRejected, "引用不存在的客户应被外键拒绝");

            bool checkRejected = false;
            try
            {
                Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(1, -5.0);");
            }
            catch (SQLiteException)
            {
                checkRejected = true;
            }
            Program.Check(checkRejected, "负金额应被 CHECK 约束拒绝");

            // 级联删除：删客户甲，其两张订单自动消失，客户乙的订单不受影响。
            Exec("DELETE FROM Customers WHERE Id = 1;");
            long remaining = ScalarLong("SELECT COUNT(*) FROM Orders;");
            Console.WriteLine("  删除客户甲后订单剩 {0} 张（应为客户乙的 1 张）", remaining);
            Program.Check(remaining == 1, "级联删除后应只剩 1 张订单");

            long violations = ScalarLong("SELECT COUNT(*) FROM pragma_foreign_key_check;");
            Program.Check(violations == 0, "foreign_key_check 应无违规行");
        }

        // ---------------------------------------------------------------
        // 演示 16：视图
        //
        // 视图是保存下来的 SELECT 查询，使用时像表一样查。
        // SQLite 的视图默认只读；配合 INSTEAD OF 触发器可以让它可写
        // （把对视图的写操作转译成对基表的操作）。
        // ---------------------------------------------------------------
        private static void Demo16Views()
        {
            Program.PrintSection("演示 16：视图（联表聚合视图 + INSTEAD OF 触发器实现可写）");

            // 补回演示 15 删掉的客户甲数据，让汇总视图有内容可看。
            Exec("INSERT INTO Customers VALUES(1, '客户甲');");
            Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(1, 150.0);");
            Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(1, 250.0);");

            Exec("DROP VIEW IF EXISTS CustomerOrderSummary;");
            Exec(
                "CREATE VIEW CustomerOrderSummary AS " +
                "SELECT c.Id AS CustomerId, c.Name AS CustomerName, " +
                "       COUNT(o.Id) AS OrderCount, COALESCE(SUM(o.Amount), 0) AS TotalAmount " +
                "FROM Customers c LEFT JOIN Orders o ON o.CustomerId = c.Id " +
                "GROUP BY c.Id, c.Name;");

            using (SQLiteCommand command = new SQLiteCommand(
                "SELECT CustomerName, OrderCount, TotalAmount FROM CustomerOrderSummary ORDER BY CustomerId;",
                _connection))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    Console.WriteLine("  视图行：{0}，订单 {1} 张，合计 {2:F2} 元",
                        reader.GetString(0), reader.GetInt32(1), reader.GetDouble(2));
                }
            }
            long jiaOrders = ScalarLong("SELECT OrderCount FROM CustomerOrderSummary WHERE CustomerId = 1;");
            Program.Check(jiaOrders == 2, "视图中客户甲应有 2 张订单");

            // 视图默认只读：直接 INSERT 会报错。
            bool viewReadOnly = false;
            try
            {
                Exec("INSERT INTO CustomerOrderSummary(CustomerName) VALUES('客户丙');");
            }
            catch (SQLiteException)
            {
                viewReadOnly = true;
            }
            Program.Check(viewReadOnly, "无 INSTEAD OF 触发器时视图应只读");

            // 给视图加 INSTEAD OF INSERT 触发器：往视图插客户名，
            // 实际写入 Customers 基表（NEW 是视图行，取其 CustomerName 列）。
            Exec(
                "CREATE TRIGGER trg_ViewInsertCustomer INSTEAD OF INSERT ON CustomerOrderSummary " +
                "BEGIN " +
                "    INSERT INTO Customers(Name) VALUES(NEW.CustomerName); " +
                "END;");
            Exec("INSERT INTO CustomerOrderSummary(CustomerName) VALUES('客户丙');");
            long bingCount = ScalarLong("SELECT COUNT(*) FROM Customers WHERE Name = '客户丙';");
            Program.Check(bingCount == 1, "经 INSTEAD OF 触发器应把客户丙写入基表");
        }

        // ---------------------------------------------------------------
        // 演示 17：触发器
        //
        // 触发器是「事件发生时自动执行的 SQL」：AFTER 触发器适合记审计日志，
        // BEFORE 触发器配合 RAISE(ABORT) 可做数据校验拦截。
        // ---------------------------------------------------------------
        private static void Demo17Triggers()
        {
            Program.PrintSection("演示 17：触发器（审计日志 + RAISE(ABORT) 校验拦截）");

            Exec("DROP TABLE IF EXISTS AuditLog;");
            Exec(
                "CREATE TABLE AuditLog (" +
                "    Id        INTEGER PRIMARY KEY," +
                "    TableName TEXT," +
                "    Action    TEXT," +
                "    OldValue  TEXT," +
                "    NewValue  TEXT," +
                "    ChangedAt TEXT" +
                ");");

            // AFTER UPDATE 触发器：订单金额被改时，把旧值/新值记入审计表。
            // OLD/NEW 分别代表修改前、修改后的整行。
            Exec(
                "CREATE TRIGGER trg_OrdersAudit AFTER UPDATE OF Amount ON Orders " +
                "BEGIN " +
                "    INSERT INTO AuditLog(TableName, Action, OldValue, NewValue, ChangedAt) " +
                "    VALUES('Orders', 'UPDATE Amount', CAST(OLD.Amount AS TEXT), CAST(NEW.Amount AS TEXT), " +
                "           datetime('now', 'localtime')); " +
                "END;");

            long orderId = ScalarLong("SELECT MIN(Id) FROM Orders;");
            Exec("UPDATE Orders SET Amount = Amount + 10 WHERE Id = " + orderId.ToString() + ";");
            string audit = ScalarString("SELECT OldValue || ' -> ' || NewValue FROM AuditLog ORDER BY Id DESC LIMIT 1;");
            Console.WriteLine("  审计日志记录：订单 {0} 金额 {1}", orderId, audit);
            Program.Check(audit != null && audit.Contains("->"), "金额修改应被审计触发器记录");

            // BEFORE INSERT 校验触发器：金额超过 100000 直接中止并报错。
            Exec(
                "CREATE TRIGGER trg_OrdersAmountGuard BEFORE INSERT ON Orders " +
                "WHEN NEW.Amount > 100000 " +
                "BEGIN " +
                "    SELECT RAISE(ABORT, '订单金额超过上限 100000'); " +
                "END;");

            bool guardHit = false;
            string guardMessage = null;
            try
            {
                Exec("INSERT INTO Orders(CustomerId, Amount) VALUES(2, 200000.0);");
            }
            catch (SQLiteException ex)
            {
                guardHit = true;
                guardMessage = ex.Message;
            }
            Console.WriteLine("  超限插入被拦截，错误信息：{0}", guardMessage);
            Program.Check(guardHit && guardMessage != null && guardMessage.Contains("超过上限"),
                "超限金额应被 BEFORE 触发器以 RAISE(ABORT) 拦截");
        }

        // ---------------------------------------------------------------
        // 演示 18：内置函数
        //
        // SQLite 内置函数覆盖字符串、数值、日期、聚合、条件五大类。
        // 日期函数以文本/儒略日为中心：date/datetime/strftime/julianday。
        // ---------------------------------------------------------------
        private static void Demo18BuiltinFunctions()
        {
            Program.PrintSection("演示 18：内置函数（字符串 / 数值 / 日期 / 聚合 / 条件）");

            // 字符串函数
            string s = ScalarString(
                "SELECT length('SQLite演示') || '|' || substr('SQLite演示', 1, 6) || '|' ||" +
                " upper('abc') || '|' || replace('a-b-c', '-', '+') || '|' || trim('  x  ') || '|' || instr('hello', 'll');");
            Console.WriteLine("  字符串函数：{0}", s);
            Program.Check(s == "8|SQLite|ABC|a+b+c|x|3", "字符串函数组合结果应正确");

            // 数值函数
            string n = ScalarString("SELECT abs(-7) || '|' || round(3.14159, 2) || '|' || max(1, 9, 4) || '|' || printf('%05d', 42);");
            Console.WriteLine("  数值/格式化函数：{0}", n);
            Program.Check(n == "7|3.14|9|00042", "数值函数组合结果应正确");

            // 日期函数：计算两个日期相差天数、给日期加 30 天、取年月。
            string d = ScalarString(
                "SELECT CAST(julianday('2026-12-31') - julianday('2026-12-03') AS INTEGER) || '|' ||" +
                " date('2026-12-03', '+30 days') || '|' || strftime('%Y年%m月', '2026-12-03');");
            Console.WriteLine("  日期函数：{0}", d);
            Program.Check(d == "28|2027-01-02|2026年12月", "日期函数组合结果应正确");

            // 条件函数：coalesce 取第一个非空，CASE 做分支，iif 三目（3.32+）。
            string c = ScalarString(
                "SELECT coalesce(NULL, '兜底值') || '|' ||" +
                " CASE WHEN 85 >= 60 THEN '及格' ELSE '不及格' END || '|' || iif(1 > 0, '真', '假');");
            Console.WriteLine("  条件函数：{0}", c);
            Program.Check(c == "兜底值|及格|真", "条件函数组合结果应正确");

            // 聚合函数：group_concat 把多行拼成一个字符串。
            string g = ScalarString("SELECT group_concat(Name, '、') FROM (SELECT Name FROM Customers ORDER BY Id);");
            Console.WriteLine("  group_concat 拼接客户名：{0}", g);
            Program.Check(g != null && g.Contains("客户甲") && g.Contains("客户乙"),
                "group_concat 应拼接全部客户名");

            // hex/randomblob：生成随机字节并以十六进制显示（只验长度，不验具体值）。
            long hexLen = ScalarLong("SELECT length(hex(randomblob(8)));");
            Program.Check(hexLen == 16, "randomblob(8) 的十六进制应为 16 字符");
        }

        // ---------------------------------------------------------------
        // 演示 19：自定义函数
        //
        // SQLite 允许宿主程序把自己的函数注册进引擎，在 SQL 里像内置函数
        // 一样调用。System.Data.SQLite 的做法：派生 SQLiteFunction、
        // 标 [SQLiteFunction] 特性，再用 connection.BindFunction 绑到连接。
        // 标量函数重写 Invoke，聚合函数重写 Step + Final。
        // 注意：自定义函数只存在于当前连接，换连接需重新注册；
        // 它不像存储过程那样存放在数据库文件里。
        // ---------------------------------------------------------------
        private static void Demo19CustomFunctions()
        {
            Program.PrintSection("演示 19：自定义函数（C# 方法注册为 SQL 标量函数与聚合函数）");

            // 注册标量函数 mask_phone：手机号脱敏 13812345678 -> 138****5678
            _connection.BindFunction(
                new SQLiteFunctionAttribute { Name = "mask_phone", Arguments = 1, FuncType = FunctionType.Scalar },
                new MaskPhoneFunction());

            // 注册标量函数 cn_money：金额转中文大写
            _connection.BindFunction(
                new SQLiteFunctionAttribute { Name = "cn_money", Arguments = 1, FuncType = FunctionType.Scalar },
                new CnMoneyFunction());

            // 注册聚合函数 weighted_avg：加权平均 weighted_avg(值, 权重)
            _connection.BindFunction(
                new SQLiteFunctionAttribute { Name = "weighted_avg", Arguments = 2, FuncType = FunctionType.Aggregate },
                new WeightedAvgFunction());

            string masked = ScalarString("SELECT mask_phone('13812345678');");
            Console.WriteLine("  mask_phone('13812345678') = {0}", masked);
            Program.Check(masked == "138****5678", "mask_phone 脱敏结果应正确");

            string money = ScalarString("SELECT cn_money(123.45);");
            Console.WriteLine("  cn_money(123.45) = {0}", money);
            Program.Check(money == "壹佰贰拾叁元肆角伍分", "cn_money 中文大写应正确");
            Program.Check(ScalarString("SELECT cn_money(1000);") == "壹仟元整", "cn_money(1000) 应为壹仟元整");

            // 在真实查询里使用：给客户表加一列演示用手机号后批量脱敏展示。
            Exec("DROP TABLE IF EXISTS ScoreDemo;");
            Exec("CREATE TABLE ScoreDemo(Student TEXT, Score REAL, Credit REAL);");
            Exec("INSERT INTO ScoreDemo VALUES('学生甲', 90, 3), ('学生甲', 80, 2), ('学生乙', 70, 4), ('学生乙', 100, 1);");
            double jiaAvg = ScalarDouble("SELECT weighted_avg(Score, Credit) FROM ScoreDemo WHERE Student = '学生甲';");
            double yiAvg = ScalarDouble("SELECT weighted_avg(Score, Credit) FROM ScoreDemo WHERE Student = '学生乙';");
            Console.WriteLine("  加权平均：学生甲 {0:F2}（(90*3+80*2)/5），学生乙 {1:F2}（(70*4+100*1)/5）", jiaAvg, yiAvg);
            Program.Check(Math.Abs(jiaAvg - 86.0) < 0.001, "学生甲加权平均应为 86");
            Program.Check(Math.Abs(yiAvg - 76.0) < 0.001, "学生乙加权平均应为 76");
        }

        // ---------------------------------------------------------------
        // 演示 20：CTE 与窗口函数
        //
        // CTE（WITH 子句）把复杂查询拆成命名子查询，递归 CTE 可遍历树形结构；
        // 窗口函数（3.25+）在保留明细行的同时做分组排名/累计，
        // 是「每组取第一名」这类需求的利器。
        // ---------------------------------------------------------------
        private static void Demo20CteAndWindowFunctions()
        {
            Program.PrintSection("演示 20：CTE 递归查询与窗口函数（分组排名）");

            Exec("DROP TABLE IF EXISTS OrgTree;");
            Exec("CREATE TABLE OrgTree(Id INTEGER PRIMARY KEY, Name TEXT, ParentId INTEGER);");
            Exec("INSERT INTO OrgTree VALUES(1, '总公司', NULL), (2, '技术部', 1), (3, '市场部', 1)," +
                 " (4, '后端组', 2), (5, '前端组', 2), (6, '华东区', 3);");

            // 递归 CTE：从根节点出发逐层展开，算出层级深度与完整路径。
            string tree =
                "WITH RECURSIVE Tree(Id, Name, Depth, Path) AS (" +
                "    SELECT Id, Name, 0, Name FROM OrgTree WHERE ParentId IS NULL" +
                "    UNION ALL" +
                "    SELECT o.Id, o.Name, t.Depth + 1, t.Path || ' > ' || o.Name" +
                "    FROM OrgTree o JOIN Tree t ON o.ParentId = t.Id" +
                ") SELECT Path FROM Tree WHERE Name = '后端组';";
            string path = ScalarString(tree);
            Console.WriteLine("  递归 CTE 路径：{0}", path);
            Program.Check(path == "总公司 > 技术部 > 后端组", "递归 CTE 应算出完整层级路径");

            // 窗口函数：每个区域内按销售额排名，取每区第一名。
            Exec("DROP TABLE IF EXISTS SalesDemo;");
            Exec("CREATE TABLE SalesDemo(Region TEXT, Salesperson TEXT, Amount REAL);");
            Exec("INSERT INTO SalesDemo VALUES('华东', '销售甲', 500), ('华东', '销售乙', 800), ('华东', '销售丙', 300)," +
                 " ('华北', '销售丁', 600), ('华北', '销售戊', 450);");

            string topQuery =
                "SELECT Region, Salesperson FROM (" +
                "    SELECT Region, Salesperson, ROW_NUMBER() OVER (PARTITION BY Region ORDER BY Amount DESC) AS Rn" +
                "    FROM SalesDemo" +
                ") WHERE Rn = 1 ORDER BY Region;";
            List<string> tops = new List<string>();
            using (SQLiteCommand command = new SQLiteCommand(topQuery, _connection))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    tops.Add(reader.GetString(0) + "=" + reader.GetString(1));
                }
            }
            Console.WriteLine("  各区销冠：{0}", string.Join("，", tops.ToArray()));
            Program.Check(tops.Count == 2 && tops.Contains("华东=销售乙") && tops.Contains("华北=销售丁"),
                "窗口函数应选出各区第一名");
        }

        // ---------------------------------------------------------------
        // 演示 21：字符串与编码
        //
        // 与 MySQL 的关键差异：MySQL 有服务器/库/表/列多级字符集与排序规则
        // （utf8mb4、utf8mb4_unicode_ci 等）；SQLite 只有「数据库级编码」
        // 一个开关（UTF-8 / UTF-16le / UTF-16be），建库时定死、之后不可改，
        // 没有列级字符集。排序规则内置三种：BINARY（按字节）、NOCASE
        // （仅 ASCII 大小写折叠）、RTRIM（忽略尾随空格），其余靠自定义。
        // ---------------------------------------------------------------
        private static void Demo21StringEncoding(string mainDatabasePath)
        {
            Program.PrintSection("演示 21：字符串与编码（数据库编码 / 长度语义 / NOCASE 边界 / 自定义排序）");

            // 主库编码：默认 UTF-8。库已建表后再改 PRAGMA encoding 不会生效，
            // 它只在空库、第一张表创建之前设置才有意义。
            string encoding = ScalarString("PRAGMA encoding;");
            Console.WriteLine("  主库编码：{0}", encoding);
            Program.Check(encoding == "UTF-8", "主库编码应为默认 UTF-8");

            // 在独立的空库上演示「建库时定编码」：先设 UTF-16le 再建表。
            string tempDb = Path.Combine(Path.GetDirectoryName(mainDatabasePath), "encoding-demo.db");
            DeleteDbFiles(tempDb);
            using (SQLiteConnection tempConnection = new SQLiteConnection("Data Source=" + tempDb + ";Version=3;"))
            {
                tempConnection.Open();
                using (SQLiteCommand command = new SQLiteCommand("PRAGMA encoding = 'UTF-16le';", tempConnection))
                {
                    command.ExecuteNonQuery();
                }
                using (SQLiteCommand command = new SQLiteCommand("CREATE TABLE T(V TEXT); INSERT INTO T VALUES('编码演示');", tempConnection))
                {
                    command.ExecuteNonQuery();
                }
                string tempEncoding;
                string tempValue;
                using (SQLiteCommand command = new SQLiteCommand("PRAGMA encoding;", tempConnection))
                {
                    tempEncoding = (string)command.ExecuteScalar();
                }
                using (SQLiteCommand command = new SQLiteCommand("SELECT V FROM T;", tempConnection))
                {
                    tempValue = (string)command.ExecuteScalar();
                }
                Console.WriteLine("  临时库编码：{0}，中文往返：{1}", tempEncoding, tempValue);
                Program.Check(tempEncoding == "UTF-16le", "空库预设编码应生效为 UTF-16le");
                Program.Check(tempValue == "编码演示", "UTF-16le 库中文存取应无损");
            }
            DeleteDbFiles(tempDb);

            // length() 数的是字符（Unicode 码点）数，不是字节数；
            // 要字节数先 CAST AS BLOB。截断/定宽处理时这是经典坑。
            long charLen = ScalarLong("SELECT length('你好');");
            long byteLen = ScalarLong("SELECT length(CAST('你好' AS BLOB));");
            long emojiLen = ScalarLong("SELECT length('😀');");
            Console.WriteLine("  length('你好') = {0} 字符，字节数 = {1}；length('😀') = {2}", charLen, byteLen, emojiLen);
            Program.Check(charLen == 2 && byteLen == 6, "「你好」应为 2 字符 / 6 字节（UTF-8）");
            Program.Check(emojiLen == 1, "emoji 应计 1 个字符（码点）");

            // 中文 + emoji 往返：.NET string(UTF-16) 与库内 UTF-8 自动互转。
            Exec("DROP TABLE IF EXISTS EncodingDemo;");
            Exec("CREATE TABLE EncodingDemo(V TEXT);");
            string mixed = "中文测试😀🎉 mixed ABC";
            using (SQLiteCommand command = new SQLiteCommand("INSERT INTO EncodingDemo VALUES(@V);", _connection))
            {
                command.Parameters.AddWithValue("@V", mixed);
                command.ExecuteNonQuery();
            }
            string roundTrip = ScalarString("SELECT V FROM EncodingDemo;");
            Program.Check(roundTrip == mixed, "中文+emoji 混合文本往返应逐字一致");

            // NOCASE 只折叠 ASCII：'A'='a' 成立，'Ä'='ä' 不成立。
            long asciiEq = ScalarLong("SELECT 'A' = 'a' COLLATE NOCASE;");
            long accentEq = ScalarLong("SELECT 'Ä' = 'ä' COLLATE NOCASE;");
            long likeHit = ScalarLong("SELECT 'ABC' LIKE 'a%';");
            Console.WriteLine("  NOCASE：'A'='a' -> {0}，'Ä'='ä' -> {1}；LIKE 'a%' 匹配 'ABC' -> {2}",
                asciiEq, accentEq, likeHit);
            Program.Check(asciiEq == 1 && accentEq == 0 && likeHit == 1,
                "NOCASE/LIKE 的大小写不敏感应仅对 ASCII 有效");

            // 默认 BINARY 排序按 Unicode 码点：张(U+5F20) < 李(U+674E) < 王(U+738B)，
            // 不是拼音序（拼音序应为 李 < 王 < 张）。要拼音序需自定义排序规则。
            Exec("DROP TABLE IF EXISTS NameDemo;");
            Exec("CREATE TABLE NameDemo(Name TEXT);");
            Exec("INSERT INTO NameDemo VALUES('张三'), ('李四'), ('王五');");
            string binaryOrder = ScalarString("SELECT group_concat(Name, ',') FROM (SELECT Name FROM NameDemo ORDER BY Name);");
            Console.WriteLine("  默认排序（码点序）：{0}", binaryOrder);
            Program.Check(binaryOrder == "张三,李四,王五", "默认排序应为码点序 张<李<王");

            // 自定义排序规则 PINYIN_FIRST：按首字拼音首字母排序。
            _connection.BindFunction(
                new SQLiteFunctionAttribute { Name = "PINYIN_FIRST", Arguments = 2, FuncType = FunctionType.Collation },
                new PinyinCollationFunction());
            string pinyinOrder = ScalarString(
                "SELECT group_concat(Name, ',') FROM (SELECT Name FROM NameDemo ORDER BY Name COLLATE PINYIN_FIRST);");
            Console.WriteLine("  自定义排序（拼音首字母序）：{0}", pinyinOrder);
            Program.Check(pinyinOrder == "李四,王五,张三", "拼音首字母序应为 李(L)<王(W)<张(Z)");
        }

        // ---------------------------------------------------------------
        // 演示 22：收尾检查
        // ---------------------------------------------------------------
        private static void Demo22FinalChecks(string databasePath)
        {
            Program.PrintSection("演示 22：收尾检查（完整性校验 + 库内对象清单）");

            string integrity = ScalarString("PRAGMA integrity_check;");
            Console.WriteLine("  integrity_check：{0}", integrity);
            Program.Check(integrity == "ok", "数据库完整性检查应为 ok");

            long fkViolations = ScalarLong("SELECT COUNT(*) FROM pragma_foreign_key_check;");
            Program.Check(fkViolations == 0, "外键完整性检查应无违规");

            List<string> objects = new List<string>();
            using (SQLiteCommand command = new SQLiteCommand(
                "SELECT type || ':' || name FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type, name;",
                _connection))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    objects.Add(reader.GetString(0));
                }
            }
            Console.WriteLine("  库内对象（{0} 个）：{1}", objects.Count, string.Join("；", objects.ToArray()));
            Program.Check(objects.Count >= 15, "库内应有本次演示创建的表/视图/触发器/索引");

            // WAL 模式下最新数据可能还在 -wal 文件里，先做一次检查点
            // 把日志合并进主库，再量文件大小才准确。
            Exec("PRAGMA wal_checkpoint(TRUNCATE);");
            FileInfo fileInfo = new FileInfo(databasePath);
            Console.WriteLine("  数据库文件大小（检查点后）：{0} 字节", fileInfo.Length);
        }

        // ---------------- 内部辅助方法 ----------------

        private static void Exec(string sql)
        {
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.ExecuteNonQuery();
            }
        }

        private static string ScalarString(string sql)
        {
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                object value = command.ExecuteScalar();
                return value == null || value == DBNull.Value ? null : value.ToString();
            }
        }

        private static long ScalarLong(string sql)
        {
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                return Convert.ToInt64(command.ExecuteScalar());
            }
        }

        private static double ScalarDouble(string sql)
        {
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                return Convert.ToDouble(command.ExecuteScalar());
            }
        }

        /// <summary>取 EXPLAIN QUERY PLAN 的 detail 列文本（多行合并）。</summary>
        private static string ExplainPlan(string sql)
        {
            StringBuilder builder = new StringBuilder();
            using (SQLiteCommand command = new SQLiteCommand("EXPLAIN QUERY PLAN " + sql, _connection))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (builder.Length > 0)
                    {
                        builder.Append(" | ");
                    }
                    builder.Append(reader.GetString(3)); // detail 列
                }
            }
            return builder.ToString();
        }

        private static void DeleteDbFiles(string databasePath)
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

    /// <summary>
    /// 自定义标量函数 mask_phone：手机号脱敏。
    /// 标量函数重写 Invoke，入参为 object 数组，返回值即 SQL 函数结果。
    /// </summary>
    internal class MaskPhoneFunction : SQLiteFunction
    {
        public override object Invoke(object[] args)
        {
            string phone = args[0] as string;
            if (phone == null || phone.Length < 7)
            {
                return phone;
            }
            return phone.Substring(0, 3) + "****" + phone.Substring(phone.Length - 4);
        }
    }

    /// <summary>
    /// 自定义标量函数 cn_money：金额（元）转中文大写。
    /// 支持 0 ~ 99999999.99，演示实现覆盖拾/佰/仟/万位与角分。
    /// </summary>
    internal class CnMoneyFunction : SQLiteFunction
    {
        private static readonly string[] Digits = new string[]
            { "零", "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖" };
        private static readonly string[] Units = new string[] { "", "拾", "佰", "仟" };

        public override object Invoke(object[] args)
        {
            double amount = Convert.ToDouble(args[0]);
            long cents = (long)Math.Round(amount * 100.0);
            long integerPart = cents / 100;
            int jiao = (int)((cents % 100) / 10);
            int fen = (int)(cents % 10);

            StringBuilder builder = new StringBuilder();
            builder.Append(ConvertInteger(integerPart));
            builder.Append("元");
            if (jiao == 0 && fen == 0)
            {
                builder.Append("整");
            }
            else
            {
                if (jiao > 0)
                {
                    builder.Append(Digits[jiao]);
                    builder.Append("角");
                }
                if (fen > 0)
                {
                    builder.Append(Digits[fen]);
                    builder.Append("分");
                }
            }
            return builder.ToString();
        }

        /// <summary>整数部分转大写：按万分节，节内处理零的省略规则。</summary>
        private static string ConvertInteger(long value)
        {
            if (value == 0)
            {
                return "零";
            }
            string wanSection = ConvertSection((int)(value / 10000));
            string lowSection = ConvertSection((int)(value % 10000));
            StringBuilder builder = new StringBuilder();
            if (wanSection.Length > 0)
            {
                builder.Append(wanSection);
                builder.Append("万");
            }
            if (lowSection.Length > 0)
            {
                // 万节非空且个节最高位为零时补一个零（如壹万零壹）。
                if (wanSection.Length > 0 && value % 10000 < 1000)
                {
                    builder.Append("零");
                }
                builder.Append(lowSection);
            }
            return builder.ToString();
        }

        /// <summary>四位一节的转换：连续零只读一个，末尾零不读。</summary>
        private static string ConvertSection(int section)
        {
            if (section == 0)
            {
                return string.Empty;
            }
            StringBuilder builder = new StringBuilder();
            bool pendingZero = false;
            for (int pos = 3; pos >= 0; pos--)
            {
                int digit = section / (int)Math.Pow(10, pos) % 10;
                if (digit == 0)
                {
                    pendingZero = builder.Length > 0;
                }
                else
                {
                    if (pendingZero)
                    {
                        builder.Append("零");
                        pendingZero = false;
                    }
                    builder.Append(Digits[digit]);
                    builder.Append(Units[pos]);
                }
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// 自定义聚合函数 weighted_avg(值, 权重)：加权平均。
    /// 聚合函数重写 Step（逐行累积，context 在行间传递）与 Final（收尾出结果）。
    /// </summary>
    internal class WeightedAvgFunction : SQLiteFunction
    {
        public override void Step(object[] args, int nArgs, ref object context)
        {
            double[] state = context as double[];
            if (state == null)
            {
                state = new double[2]; // [0]=加权和，[1]=权重和
                context = state;
            }
            double value = Convert.ToDouble(args[0]);
            double weight = Convert.ToDouble(args[1]);
            state[0] += value * weight;
            state[1] += weight;
        }

        public override object Final(object context)
        {
            double[] state = context as double[];
            if (state == null || state[1] == 0)
            {
                return null;
            }
            return state[0] / state[1];
        }
    }

    /// <summary>
    /// 自定义排序规则 PINYIN_FIRST：按首字拼音首字母排序，
    /// 同字母时按 Unicode 码点序。排序规则重写 Compare，
    /// 返回负数/零/正数表示 a 小于/等于/大于 b。
    /// 演示字典只覆盖常用姓氏首字，未收录的字按码点序兜底。
    /// </summary>
    internal class PinyinCollationFunction : SQLiteFunction
    {
        private static readonly Dictionary<char, char> Initials = BuildInitials();

        public override int Compare(string x, string y)
        {
            char ix = GetInitial(x);
            char iy = GetInitial(y);
            if (ix != iy)
            {
                return ix < iy ? -1 : 1;
            }
            return string.CompareOrdinal(x, y);
        }

        private static char GetInitial(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return '\0';
            }
            char initial;
            if (Initials.TryGetValue(value[0], out initial))
            {
                return initial;
            }
            return value[0]; // 未收录：以原字符码点兜底
        }

        private static Dictionary<char, char> BuildInitials()
        {
            Dictionary<char, char> map = new Dictionary<char, char>();
            // 常用姓氏首字 -> 拼音首字母（演示子集）
            string pairs =
                "张Z李L王W刘L陈C杨Y黄H周Z吴W徐X孙S胡H朱Z高G林L何H郭G马M罗L梁L宋S郑Z谢X韩H唐T冯F于Y董D萧X程C曹C袁Y邓D许X傅F沈S曾Z彭P吕L苏S卢L蒋J蔡C贾J丁D魏W薛X叶Y阎Y余Y潘P杜D戴D夏X钟Z汪W田T任R姜J范F方F石S姚Y谭T廖L邹Z熊X金J陆L郝H孔K白B崔C康K毛M邱Q秦Q江J史S顾G侯H邵S孟M龙L万W段D雷L钱Q汤T尹Y黎L易Y常C武W莫M贺H赖L龚G文W";
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                map[pairs[i]] = pairs[i + 1];
            }
            return map;
        }
    }
}
