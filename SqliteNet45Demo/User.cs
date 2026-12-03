using System;

namespace SqliteNet45Demo
{
    /// <summary>
    /// 用户实体类，对应数据库中的 Users 表。
    ///
    /// 说明：
    /// 1. 本示例采用「实体类 + 仓储类」的分层写法：实体类只负责承载数据，
    ///    所有 SQL 操作集中在 UserRepository 中，业务代码不直接拼 SQL。
    /// 2. CreatedAt 在数据库中以 TEXT 形式存储（ISO 8601 格式字符串），
    ///    读取时再解析回 DateTime。这样做的好处是数据库文件用任何工具打开
    ///    都能直接看懂时间，且排序、比较都按字符串即可完成。
    /// </summary>
    public class User
    {
        /// <summary>主键，由数据库自增生成（INTEGER PRIMARY KEY AUTOINCREMENT）。</summary>
        public long Id { get; set; }

        /// <summary>姓名。</summary>
        public string Name { get; set; }

        /// <summary>年龄。</summary>
        public int Age { get; set; }

        /// <summary>邮箱，数据库中建有 UNIQUE 约束，不允许重复。</summary>
        public string Email { get; set; }

        /// <summary>创建时间（本地时间）。</summary>
        public DateTime CreatedAt { get; set; }

        /// <summary>
        /// 无参构造函数。
        /// 注意：这里刻意不在属性上使用 C# 6.0 的「自动属性初始化器」
        /// （例如 public string Name { get; set; } = "";），
        /// 因为本项目要求能在 VS2013（C# 5.0）上编译，初始化统一放在构造函数里。
        /// </summary>
        public User()
        {
            Name = string.Empty;
            Email = string.Empty;
            CreatedAt = DateTime.Now;
        }

        /// <summary>便于控制台输出的单行描述。</summary>
        public override string ToString()
        {
            return string.Format("Id={0,-4} 姓名={1,-10} 年龄={2,-3} 邮箱={3,-28} 创建时间={4}",
                Id, Name, Age, Email, CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"));
        }
    }
}
