using System;
using System.Collections.Generic;
using System.Text;

namespace Viv.Contracts.Abstractions.Enums
{
    public enum VivConnType
    {
        Redis,
        RabbitMQ,
        PostgreSQL,
        SqlServer,
        MySql,
        Oracle,
        MongoDB,
        Mqtt,
        /// <summary>Pulsar（MQ 传输，Provider = Pulsar 时发布失败包这个类型）</summary>
        Pulsar,
    }
}
