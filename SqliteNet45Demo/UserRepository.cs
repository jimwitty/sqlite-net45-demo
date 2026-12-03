using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace SqliteNet45Demo
{
    /// <summary>
    /// 用户数据仓储：封装对 Users 表的全部 SQLite 操作。
    ///
    /// 本类演示的要点：
    /// 1. 连接字符串的构造（SQLiteConnectionStringBuilder）；
    /// 2. PRAGMA 设置（WAL 日志模式、外键开关、同步级别）；
    /// 3. 新增 / 修改 / 删除 / 查询，以及对应的批量操作；
    /// 4. 事务的开启、提交与回滚；
    /// 5. 全部使用参数化查询（@参数名），从根本上杜绝 SQL 注入。
    ///
    /// 线程说明：SQLiteConnection 不是线程安全的。本示例为单线程控制台程序，
    /// 全程共用一个连接；多线程程序应为每个线程创建独立连接，或加锁串行访问。
    /// </summary>
    public class UserRepository : IDisposable
    {
        private readonly SQLiteConnection _connection;

        /// <summary>
        /// 打开数据库连接并完成初始化设置。
        /// 数据库文件不存在时，SQLite 会自动创建空文件，首次建表后即可使用。
        /// </summary>
        /// <param name="databaseFilePath">数据库文件路径（相对或绝对路径均可）。</param>
        public UserRepository(string databaseFilePath)
        {
            // 使用 SQLiteConnectionStringBuilder 构造连接字符串，
            // 好处是每个选项都有明确的属性名，不用手写一长串分号分隔的字符串。
            SQLiteConnectionStringBuilder builder = new SQLiteConnectionStringBuilder();
            builder.DataSource = databaseFilePath;   // 数据库文件路径
            builder.Version = 3;                      // SQLite 文件格式版本，固定填 3
            builder.JournalMode = SQLiteJournalModeEnum.Wal;
            // WAL（Write-Ahead Logging，预写日志）模式：
            // 写操作先记入 -wal 日志文件再合并进主库，读写互不阻塞、
            // 并发读性能明显优于默认的回滚日志模式，适合绝大多数应用场景。
            builder.SyncMode = SynchronizationModes.Normal;
            // Normal 同步级别在 WAL 模式下兼顾安全与速度：
            // 进程崩溃不丢数据，操作系统崩溃/断电时可能丢失最后一次事务。
            // 对数据绝对不能丢的场景可改为 Full（更慢）。
            builder.ForeignKeys = true;
            // SQLite 默认不强制外键约束，必须显式开启（连接级开关）。

            _connection = new SQLiteConnection(builder.ToString());
            _connection.Open();
        }

        /// <summary>
        /// 创建 Users 表（若不存在）及常用索引。
        /// CREATE TABLE IF NOT EXISTS 保证重复执行不出错，适合程序启动时调用。
        /// </summary>
        public void CreateTableIfNotExists()
        {
            string sql =
                "CREATE TABLE IF NOT EXISTS Users (" +
                "    Id        INTEGER PRIMARY KEY AUTOINCREMENT," +
                "    Name      TEXT    NOT NULL," +
                "    Age       INTEGER NOT NULL," +
                "    Email     TEXT    NOT NULL UNIQUE," +
                "    CreatedAt TEXT    NOT NULL" +
                ");" +
                // 按年龄查询很常见，给 Age 建索引可加速范围查询。
                "CREATE INDEX IF NOT EXISTS IX_Users_Age ON Users(Age);";

            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// 新增一条用户记录，并把数据库生成的自增 Id 回填到实体对象。
        /// </summary>
        /// <returns>受影响的行数，成功时为 1。</returns>
        public int Insert(User user)
        {
            // 参数化写法：SQL 中只出现占位符 @Name 等，
            // 真实值通过 Parameters 传入，永远不会被当作 SQL 语句解析。
            string sql = "INSERT INTO Users(Name, Age, Email, CreatedAt) VALUES(@Name, @Age, @Email, @CreatedAt);";

            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                AddUserParameters(command, user);
                int affected = command.ExecuteNonQuery();

                // last_insert_rowid() 返回本连接最近一次插入的自增主键。
                command.CommandText = "SELECT last_insert_rowid();";
                user.Id = (long)command.ExecuteScalar();
                return affected;
            }
        }

        /// <summary>
        /// 批量新增：在一个事务内复用同一个命令对象循环插入。
        ///
        /// 为什么必须用事务：SQLite 默认每条语句自动提交一次，
        /// 逐条提交意味着每条都要写一次磁盘日志，速度慢两个数量级；
        /// 把整批放进一个事务，只在提交时落盘一次，且中途失败可整体回滚。
        /// </summary>
        /// <returns>成功插入的总行数。</returns>
        public int InsertBatch(IList<User> users)
        {
            int total = 0;
            string sql = "INSERT INTO Users(Name, Age, Email, CreatedAt) VALUES(@Name, @Age, @Email, @CreatedAt);";

            using (SQLiteTransaction transaction = _connection.BeginTransaction())
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection, transaction))
            {
                // 参数对象只创建一次，循环中只改 Value，避免重复分配。
                SQLiteParameter pName = command.Parameters.Add("@Name", System.Data.DbType.String);
                SQLiteParameter pAge = command.Parameters.Add("@Age", System.Data.DbType.Int32);
                SQLiteParameter pEmail = command.Parameters.Add("@Email", System.Data.DbType.String);
                SQLiteParameter pCreatedAt = command.Parameters.Add("@CreatedAt", System.Data.DbType.String);

                foreach (User user in users)
                {
                    pName.Value = user.Name;
                    pAge.Value = user.Age;
                    pEmail.Value = user.Email;
                    pCreatedAt.Value = FormatDateTime(user.CreatedAt);
                    total += command.ExecuteNonQuery();
                }

                transaction.Commit();
            }
            return total;
        }

        /// <summary>
        /// 按主键查询一条记录；不存在时返回 null。
        /// </summary>
        public User GetById(long id)
        {
            string sql = "SELECT Id, Name, Age, Email, CreatedAt FROM Users WHERE Id = @Id;";

            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.Parameters.AddWithValue("@Id", id);
                using (SQLiteDataReader reader = command.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        return ReadUser(reader);
                    }
                    return null;
                }
            }
        }

        /// <summary>
        /// 查询全部记录（按 Id 升序）。
        /// 数据量大时不要无条件全表查询，应改用 QueryPaged 分页。
        /// </summary>
        public List<User> GetAll()
        {
            string sql = "SELECT Id, Name, Age, Email, CreatedAt FROM Users ORDER BY Id ASC;";
            return QueryUsers(sql, null);
        }

        /// <summary>
        /// 条件查询：年龄在 [minAge, maxAge] 区间内，且姓名包含关键字。
        /// 关键字为空时不加姓名条件。
        /// </summary>
        public List<User> QueryByAgeAndName(int minAge, int maxAge, string nameKeyword)
        {
            // 条件个数不固定时，用 List 收集条件片段再拼 WHERE，
            // 但每个值仍然走参数绑定，拼接的只是固定的条件模板，不含用户输入。
            List<string> conditions = new List<string>();
            conditions.Add("Age >= @MinAge");
            conditions.Add("Age <= @MaxAge");
            if (!string.IsNullOrEmpty(nameKeyword))
            {
                conditions.Add("Name LIKE @NameKeyword");
            }

            string sql = "SELECT Id, Name, Age, Email, CreatedAt FROM Users WHERE "
                + string.Join(" AND ", conditions.ToArray())
                + " ORDER BY Age ASC, Id ASC;";

            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.Parameters.AddWithValue("@MinAge", minAge);
                command.Parameters.AddWithValue("@MaxAge", maxAge);
                if (!string.IsNullOrEmpty(nameKeyword))
                {
                    // LIKE 的通配符 % 拼在参数值里，而不是拼进 SQL 文本。
                    command.Parameters.AddWithValue("@NameKeyword", "%" + nameKeyword + "%");
                }
                return ReadUsers(command);
            }
        }

        /// <summary>
        /// 分页查询：LIMIT 限定每页条数，OFFSET 跳过前面的行。
        /// 同时返回总行数，便于界面计算总页数。
        /// </summary>
        /// <param name="pageIndex">页码，从 1 开始。</param>
        /// <param name="pageSize">每页条数。</param>
        /// <param name="totalCount">输出参数：满足条件的总行数。</param>
        public List<User> QueryPaged(int pageIndex, int pageSize, out int totalCount)
        {
            using (SQLiteCommand countCommand = new SQLiteCommand("SELECT COUNT(*) FROM Users;", _connection))
            {
                totalCount = Convert.ToInt32(countCommand.ExecuteScalar());
            }

            string sql = "SELECT Id, Name, Age, Email, CreatedAt FROM Users ORDER BY Id ASC LIMIT @Limit OFFSET @Offset;";
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.Parameters.AddWithValue("@Limit", pageSize);
                command.Parameters.AddWithValue("@Offset", (pageIndex - 1) * pageSize);
                return ReadUsers(command);
            }
        }

        /// <summary>
        /// 聚合查询：总人数、平均年龄、最大年龄、最小年龄。
        /// 聚合在数据库端完成，只回传结果，避免把整表数据拉到内存再算。
        /// </summary>
        public void GetStatistics(out int totalCount, out double averageAge, out int maxAge, out int minAge)
        {
            string sql = "SELECT COUNT(*), AVG(Age), MAX(Age), MIN(Age) FROM Users;";
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                reader.Read();
                totalCount = reader.GetInt32(0);
                // 空表时 AVG/MAX/MIN 返回 NULL，读取前必须判空。
                averageAge = reader.IsDBNull(1) ? 0.0 : reader.GetDouble(1);
                maxAge = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
                minAge = reader.IsDBNull(3) ? 0 : reader.GetInt32(3);
            }
        }

        /// <summary>
        /// 按主键修改一条记录。
        /// </summary>
        /// <returns>受影响的行数；Id 不存在时为 0，可据此判断「改无此人」。</returns>
        public int Update(User user)
        {
            string sql = "UPDATE Users SET Name = @Name, Age = @Age, Email = @Email WHERE Id = @Id;";
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.Parameters.AddWithValue("@Name", user.Name);
                command.Parameters.AddWithValue("@Age", user.Age);
                command.Parameters.AddWithValue("@Email", user.Email);
                command.Parameters.AddWithValue("@Id", user.Id);
                return command.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// 批量修改：把所有年龄小于指定值的用户年龄加 1（一条 UPDATE 完成整批）。
        /// 能用一条语句表达的批量操作，优先一条语句，而不是循环逐条改。
        /// </summary>
        /// <returns>受影响的行数。</returns>
        public int IncreaseAgeForUsersYoungerThan(int ageExclusiveUpperBound)
        {
            string sql = "UPDATE Users SET Age = Age + 1 WHERE Age < @Bound;";
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.Parameters.AddWithValue("@Bound", ageExclusiveUpperBound);
                return command.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// 批量修改（逐条不同值）：在一个事务内按 Id 逐条更新年龄。
        /// 适用于「每行要改的值各不相同」的场景，事务保证要么全成、要么全败。
        /// </summary>
        /// <returns>受影响的总行数。</returns>
        public int UpdateAgesBatch(IDictionary<long, int> idToNewAge)
        {
            int total = 0;
            string sql = "UPDATE Users SET Age = @Age WHERE Id = @Id;";
            using (SQLiteTransaction transaction = _connection.BeginTransaction())
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection, transaction))
            {
                SQLiteParameter pAge = command.Parameters.Add("@Age", System.Data.DbType.Int32);
                SQLiteParameter pId = command.Parameters.Add("@Id", System.Data.DbType.Int64);
                foreach (KeyValuePair<long, int> pair in idToNewAge)
                {
                    pAge.Value = pair.Value;
                    pId.Value = pair.Key;
                    total += command.ExecuteNonQuery();
                }
                transaction.Commit();
            }
            return total;
        }

        /// <summary>
        /// 按主键删除一条记录。
        /// </summary>
        /// <returns>受影响的行数；Id 不存在时为 0。</returns>
        public int DeleteById(long id)
        {
            string sql = "DELETE FROM Users WHERE Id = @Id;";
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                command.Parameters.AddWithValue("@Id", id);
                return command.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// 批量删除：按 Id 列表一次删除多条。
        /// IN 列表的长度不固定，需要为每个 Id 生成一个参数占位符（@Id0、@Id1……），
        /// 值仍全部走参数绑定，禁止把 Id 直接拼进 SQL 文本。
        /// </summary>
        /// <returns>受影响的行数。</returns>
        public int DeleteBatch(IList<long> ids)
        {
            if (ids == null || ids.Count == 0)
            {
                return 0;
            }

            List<string> placeholders = new List<string>();
            using (SQLiteCommand command = new SQLiteCommand())
            {
                command.Connection = _connection;
                for (int i = 0; i < ids.Count; i++)
                {
                    string parameterName = "@Id" + i.ToString();
                    placeholders.Add(parameterName);
                    command.Parameters.AddWithValue(parameterName, ids[i]);
                }
                command.CommandText = "DELETE FROM Users WHERE Id IN ("
                    + string.Join(", ", placeholders.ToArray()) + ");";
                return command.ExecuteNonQuery();
            }
        }

        /// <summary>
        /// 事务回滚演示用：先插入一条正常记录，再插入一条邮箱重复的记录。
        /// 第二条会触发 UNIQUE 约束异常，此时回滚整个事务，
        /// 第一条「本来成功」的插入也随之撤销 —— 这正是事务原子性的体现。
        /// </summary>
        /// <returns>正常返回时为插入行数；触发约束冲突时抛出 SQLiteException。</returns>
        public int InsertTwoWithSecondDuplicatingEmail(User first, string duplicateEmail)
        {
            using (SQLiteTransaction transaction = _connection.BeginTransaction())
            {
                try
                {
                    string sql = "INSERT INTO Users(Name, Age, Email, CreatedAt) VALUES(@Name, @Age, @Email, @CreatedAt);";
                    using (SQLiteCommand command = new SQLiteCommand(sql, _connection, transaction))
                    {
                        AddUserParameters(command, first);
                        command.ExecuteNonQuery();
                    }

                    // 第二条故意使用已存在的邮箱，必然触发 UNIQUE 约束冲突。
                    using (SQLiteCommand command = new SQLiteCommand(sql, _connection, transaction))
                    {
                        command.Parameters.AddWithValue("@Name", "重复邮箱测试");
                        command.Parameters.AddWithValue("@Age", 30);
                        command.Parameters.AddWithValue("@Email", duplicateEmail);
                        command.Parameters.AddWithValue("@CreatedAt", FormatDateTime(DateTime.Now));
                        command.ExecuteNonQuery();
                    }

                    transaction.Commit();
                    return 2;
                }
                catch (SQLiteException)
                {
                    // 回滚：撤销本事务内的全部改动，然后把异常继续上抛，
                    // 由调用方决定如何提示用户。
                    transaction.Rollback();
                    throw;
                }
            }
        }

        /// <summary>
        /// 查询总行数。
        /// </summary>
        public int Count()
        {
            using (SQLiteCommand command = new SQLiteCommand("SELECT COUNT(*) FROM Users;", _connection))
            {
                return Convert.ToInt32(command.ExecuteScalar());
            }
        }

        /// <summary>
        /// 清空表数据并回收空间（演示收尾用）。
        /// DELETE 后文件不会自动变小，VACUUM 会重建数据库文件回收空闲页。
        /// </summary>
        public void ClearAllAndVacuum()
        {
            using (SQLiteCommand command = new SQLiteCommand("DELETE FROM Users;", _connection))
            {
                command.ExecuteNonQuery();
            }
            using (SQLiteCommand command = new SQLiteCommand("VACUUM;", _connection))
            {
                command.ExecuteNonQuery();
            }
        }

        // ---------------- 以下为内部辅助方法 ----------------

        /// <summary>把用户实体的字段绑定到命令参数。</summary>
        private static void AddUserParameters(SQLiteCommand command, User user)
        {
            command.Parameters.AddWithValue("@Name", user.Name);
            command.Parameters.AddWithValue("@Age", user.Age);
            command.Parameters.AddWithValue("@Email", user.Email);
            command.Parameters.AddWithValue("@CreatedAt", FormatDateTime(user.CreatedAt));
        }

        /// <summary>
        /// 时间统一存为 "yyyy-MM-dd HH:mm:ss" 文本：
        /// 定宽、字典序即时间序，任何工具打开数据库都能直接读懂。
        /// </summary>
        private static string FormatDateTime(DateTime value)
        {
            return value.ToString("yyyy-MM-dd HH:mm:ss");
        }

        /// <summary>执行查询并把结果逐行映射为 User 列表。</summary>
        private List<User> QueryUsers(string sql, Action<SQLiteCommand> bindParameters)
        {
            using (SQLiteCommand command = new SQLiteCommand(sql, _connection))
            {
                if (bindParameters != null)
                {
                    bindParameters(command);
                }
                return ReadUsers(command);
            }
        }

        /// <summary>用 DataReader 逐行读取并映射为实体列表。</summary>
        private static List<User> ReadUsers(SQLiteCommand command)
        {
            List<User> result = new List<User>();
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    result.Add(ReadUser(reader));
                }
            }
            return result;
        }

        /// <summary>把当前行映射为 User 实体。列序号与 SELECT 的列顺序一一对应。</summary>
        private static User ReadUser(SQLiteDataReader reader)
        {
            User user = new User();
            user.Id = reader.GetInt64(0);
            user.Name = reader.GetString(1);
            user.Age = reader.GetInt32(2);
            user.Email = reader.GetString(3);
            user.CreatedAt = DateTime.ParseExact(reader.GetString(4), "yyyy-MM-dd HH:mm:ss", null);
            return user;
        }

        /// <summary>关闭并释放连接。using 块结束或显式调用时执行。</summary>
        public void Dispose()
        {
            _connection.Close();
            _connection.Dispose();
        }
    }
}
