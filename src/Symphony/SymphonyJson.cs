using System.Buffers;
using System.Text.Json;

namespace Symphony.Language;

/// <summary>Explicit JSON writers avoid reflection and runtime serializer specialization; AOT safe.</summary>
internal static class SymphonyJson
{
    internal static byte[] Encode(Action<Utf8JsonWriter> write,bool indented=false)
    {
        var buffer=new ArrayBufferWriter<byte>();
        using(var writer=new Utf8JsonWriter(buffer,new JsonWriterOptions {Indented=indented}))
        {
            write(writer);writer.Flush();
        }
        return buffer.WrittenSpan.ToArray();
    }
    internal static void Vector(Utf8JsonWriter w,float[] values)
    {
        w.WriteStartArray();foreach(float v in values) w.WriteNumberValue(v);w.WriteEndArray();
    }
    internal static byte[] Kernel(Dictionary<string,float[]> values)=>Encode(w=>
    {
        w.WriteStartObject();foreach(var(name,value) in values){w.WritePropertyName(name);Vector(w,value);}w.WriteEndObject();
    });
    internal static byte[] Predictions(float[][] values)=>Encode(w=>
    {
        w.WriteStartObject();w.WriteStartArray("outputs");foreach(var value in values) Vector(w,value);w.WriteEndArray();w.WriteEndObject();
    });
    internal static byte[] Evaluation(SymphonyNeuralNetwork.Evaluation report)=>Encode(w=>
    {
        w.WriteStartObject();w.WriteNumber("loss",report.Loss);
        if(report.Accuracy is double accuracy) w.WriteNumber("accuracy",accuracy);else w.WriteNull("accuracy");
        w.WriteEndObject();
    });
    internal static byte[] Training(SymphonyNeuralNetwork.Training report)=>Encode(w=>
    {
        w.WriteStartObject();w.WriteNumber("initialLoss",report.InitialLoss);w.WriteNumber("finalLoss",report.FinalLoss);w.WriteNumber("steps",report.Steps);w.WriteEndObject();
    });
    internal static byte[] Route(SymphonyRouteRules.Resolution r)=>Encode(w=>
    {
        w.WriteStartObject();w.WriteString("primary",r.Primary);w.WriteString("secondary",r.Secondary);
        if(r.MatchedLine is int line) w.WriteNumber("matchedLine",line);else w.WriteNull("matchedLine");
        w.WriteEndObject();
    },true);
}
