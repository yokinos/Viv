using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Viv.Nana.Mqtt
{
    /// <summary>
    /// MQTT 运行指标。Meter 名仍用 <c>Viv.Nana</c>，与拆分前同一块看板。
    /// </summary>
    internal static class MqttMetrics
    {
        public const string MeterName = "Viv.Nana";

        public const string MqttPublishedInstrument = "viv.nana.mqtt.published";
        public const string MqttReceivedInstrument = "viv.nana.mqtt.received";
        public const string MqttErrorInstrument = "viv.nana.mqtt.errors";

        private static readonly Meter Meter = new(MeterName, "1.0.0");

        private static readonly Counter<long> MqttPublished = Meter.CreateCounter<long>(MqttPublishedInstrument);
        private static readonly Counter<long> MqttReceived = Meter.CreateCounter<long>(MqttReceivedInstrument);
        private static readonly Counter<long> MqttErrors = Meter.CreateCounter<long>(MqttErrorInstrument);

        private static string MqttRoot(string topic)
        {
            var i = topic.IndexOf('/');
            return i > 0 ? topic[..i] : topic;
        }

        internal static void RecordMqttPublish(string topic)
            => MqttPublished.Add(1, new TagList { { "mqtt.root", MqttRoot(topic) } });

        internal static void RecordMqttReceive(string topic)
            => MqttReceived.Add(1, new TagList { { "mqtt.root", MqttRoot(topic) } });

        internal static void RecordMqttError(string reason)
            => MqttErrors.Add(1, new TagList { { "reason", reason } });
    }
}
