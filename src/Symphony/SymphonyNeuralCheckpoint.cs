using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Symphony.Language;

/// <summary>Portable little-endian SYMN1 checkpoint; integrity and topology checked before loading.</summary>
public static class SymphonyNeuralCheckpoint
{
    private const int HeaderBytes=56, DigestBytes=32;
    public static byte[] Encode(SymphonyNeuralNetwork network)
    {
        var spec=network.Spec;
        int count=spec.Parameters*(spec.Optimizer==NeuralOptimizer.Adamw?3:1);
        var bytes=new byte[HeaderBytes+count*4+DigestBytes];
        "SYMN1\0\0\0"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8),1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12),(uint)spec.Parameters);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16),network.Steps);
        spec.Fingerprint().CopyTo(bytes,24);
        int offset=HeaderBytes;
        void Write(float[] values)
        {
            foreach(var v in values){BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset),v);offset+=4;}
        }
        Write(network.Weights);Write(network.FirstMoment);Write(network.SecondMoment);
        SHA256.HashData(bytes.AsSpan(0,offset),bytes.AsSpan(offset,DigestBytes));
        return bytes;
    }

    public static SymphonyNeuralNetwork Decode(SymphonyNeuralSpec spec,byte[] bytes)
    {
        int count=spec.Parameters*(spec.Optimizer==NeuralOptimizer.Adamw?3:1),expected=HeaderBytes+count*4+DigestBytes;
        if(bytes.Length!=expected||!bytes.AsSpan(0,8).SequenceEqual("SYMN1\0\0\0"u8)||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8))!=1||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12))!=(uint)spec.Parameters||
            !bytes.AsSpan(24,32).SequenceEqual(spec.Fingerprint())||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes.AsSpan(0,bytes.Length-DigestBytes)),bytes.AsSpan(bytes.Length-DigestBytes)))
            throw new FormatException("Invalid or incompatible SYMN1 checkpoint.");
        long steps=BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(16));
        int offset=HeaderBytes;
        float[] Read(int length)
        {
            var values=new float[length];
            for(int i=0;i<length;i++){values[i]=BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset));offset+=4;}
            return values;
        }
        var weights=Read(spec.Parameters);
        int moments=spec.Optimizer==NeuralOptimizer.Adamw?spec.Parameters:0;
        var first=Read(moments);var second=Read(moments);
        var result=new SymphonyNeuralNetwork(spec);
        result.Restore(weights,first,second,steps);
        return result;
    }
}
