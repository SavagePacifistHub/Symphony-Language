using System.Buffers.Binary;
using Symphony.Language;

internal static class Program
{
    private const string Version = "0.2.0";
    private const string Usage = """
        Symphony 0.2.0
        Usage:
          symphony --version
          symphony --runtime-info
          symphony lex SOURCE.fgsym [--output FILE.symt1]
          symphony profile-init [--output FILE.json]
          symphony validate-profile FILE.json
          symphony validate-source SOURCE.fgsym [--model MODEL.fgsym] [--profile FILE.json]
          symphony analyze-source SOURCE.fgsym [--model MODEL.fgsym] [--profile FILE.json] [--output FILE.json]
          symphony resolve-route AGENT.fgsym --text TEXT --model MODEL.fgsym [--profile FILE.json] [--output FILE.json]
          symphony run-kernel MODEL.fgsym --input FILE.json [--profile FILE.json] [--output FILE.json]
          symphony neural-init MODEL.fgsym --output WEIGHTS.symn1 [--profile FILE.json]
          symphony neural-train MODEL.fgsym --input DATA.json --output WEIGHTS.symn1 [--checkpoint OLD.symn1] [--profile FILE.json]
          symphony neural-run MODEL.fgsym --input DATA.json --checkpoint WEIGHTS.symn1 [--output FILE.json] [--profile FILE.json]
          symphony neural-evaluate MODEL.fgsym --input DATA.json --checkpoint WEIGHTS.symn1 [--output FILE.json] [--profile FILE.json]
          symphony compile-reserved SOURCE.fgsym [--profile FILE.json] [--output FILE.symp1]
          symphony inspect PLAN.symp1 [--output FILE]
        Binary artifacts go to stdout unless --output is specified.
        An agent's model must be supplied explicitly to validate-source.
        """;

    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--version")
        {
            Console.WriteLine($"Symphony {Version}");
            return 0;
        }
        if (args.Length == 1 && args[0] == "--runtime-info")
        {
            WriteArtifact(SymphonyJson.Encode(w=>
            {
                w.WriteStartObject();w.WriteString("runtime",System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported?"JIT":"AOT");
                w.WriteString("backend",SymphonyCpuMath.Backend);w.WriteNumber("processorCount",Environment.ProcessorCount);w.WriteEndObject();
            }),null);
            return 0;
        }
        if (args.Length == 1 && args[0] is "--help" or "-h")
        {
            Console.WriteLine(Usage);
            return 0;
        }

        if (args.Length == 0) return UsageError();
        var command = args[0];
        var init = command == "profile-init";
        var profileValidation = command == "validate-profile";
        var sourceValidation = command is "validate-source" or "analyze-source" or "resolve-route" or "run-kernel";
        var neural = command is "neural-init" or "neural-train" or "neural-run" or "neural-evaluate";
        sourceValidation |= neural;
        var profileAllowed = sourceValidation || command == "compile-reserved";
        if ((!init && args.Length < 2) ||
            (!init && !profileValidation && !sourceValidation && command is not ("lex" or "compile-reserved" or "inspect")) ||
            (args.Length - (init ? 1 : 2)) % 2 != 0)
            return UsageError();
        string? modelPath = null, outputPath = null, profilePath = null, routeText = null, kernelInput = null, checkpointPath = null;
        for (var i = init ? 1 : 2; i < args.Length; i += 2)
        {
            if (args[i] == "--model" && modelPath is null && sourceValidation && !neural)
                modelPath = args[i + 1];
            else if (args[i] == "--profile" && profilePath is null && profileAllowed)
                profilePath = args[i + 1];
            else if (args[i] == "--text" && routeText is null && command == "resolve-route")
                routeText = args[i + 1];
            else if (args[i] == "--input" && kernelInput is null && (command == "run-kernel" || (neural && command != "neural-init")))
                kernelInput = args[i + 1];
            else if (args[i] == "--checkpoint" && checkpointPath is null && neural && command != "neural-init")
                checkpointPath = args[i + 1];
            else if (args[i] == "--output" && outputPath is null &&
                     command is not ("validate-source" or "validate-profile"))
                outputPath = args[i + 1];
            else return UsageError();
        }
        if ((command == "resolve-route" && routeText is null) || (command == "run-kernel" && kernelInput is null)) return UsageError();

        if (neural && ((command != "neural-init" && kernelInput is null) ||
            ((command is "neural-init" or "neural-train") && outputPath is null) ||
            ((command is "neural-run" or "neural-evaluate") && checkpointPath is null))) return UsageError();
        try
        {
            if (init)
            {
                WriteArtifact(SymphonyResourceProfile.Default.Encode(), outputPath);
                return 0;
            }
            if (profileValidation)
            {
                _ = LoadProfile(args[1]);
                Console.WriteLine("Profile valid.");
                return 0;
            }
            var profile = profilePath is null ? SymphonyResourceProfile.Default : LoadProfile(profilePath);
            var inputPath = ValidateInputPath(args[1], command == "inspect" ? ".symp1" : ".fgsym");
            if (command == "inspect")
            {
                var payload = ReadBoundedFile(inputPath, SymphonyPlanEnvelopeInspector01.HeaderBytes,
                    SymphonyPlanEnvelopeInspector01.MaximumArtifactBytes);
                var request = new byte[checked(SymphonyInspectionProtocol01.RequestHeaderBytes + payload.Length)];
                "SYH1"u8.CopyTo(request);
                request[4] = 2;
                BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(8, 4), (uint)payload.Length);
                payload.CopyTo(request, SymphonyInspectionProtocol01.RequestHeaderBytes);
                var response = SymphonyInspectionProtocol01.HandleInspectionRequest(request);
                WriteArtifact(response, outputPath);
                return BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(4, 4)) == 0 ? 0 : 65;
            }

            var source = ReadBoundedFile(inputPath, 1, SymphonyLex01.MaxSourceBytes);
            if (command == "lex")
                WriteArtifact(SymphonyLex01.Encode(source), outputPath);
            else if (command == "compile-reserved")
                WriteArtifact(SymphonyReservedModelCompiler01.Compile(source, profile), outputPath);
            else
            {
                var syntax = SymphonySourceParser01.Parse(source, profile);
                if (syntax.Role == "agent")
                    ValidateAgentModelBinding(syntax, modelPath, profile);
                else if (modelPath is not null)
                    throw new FormatException("--model is only valid for an agent score.");
                if (command == "analyze-source")
                    WriteArtifact(SymphonySourceAnalysis.Encode(syntax), outputPath);
                else if (command == "run-kernel")
                {
                    if (syntax.Kernel is null) throw new FormatException("run-kernel requires a model score with a kernel stave.");
                    var data = ReadBoundedFile(ValidateInputPath(kernelInput!, ".json"), 1, SymphonyKernel.MaximumInputBytes);
                    WriteArtifact(SymphonyJson.Kernel(syntax.Kernel.Execute(data)), outputPath);
                }
                else if (neural)
                {
                    if(syntax.Neural is null) throw new FormatException("Neural commands require a model score with a neural stave.");
                    var spec=syntax.Neural;
                    var network=checkpointPath is null?new SymphonyNeuralNetwork(spec):SymphonyNeuralCheckpoint.Decode(spec,
                        ReadBoundedFile(ValidateInputPath(checkpointPath,".symn1"),1,SymphonyNeuralSpec.MaximumCheckpointBytes));
                    if(command=="neural-init"||command=="neural-train")
                    {
                        if(!string.Equals(Path.GetExtension(outputPath),".symn1",StringComparison.OrdinalIgnoreCase))
                            throw new FormatException("Neural checkpoint output must use .symn1.");
                        if(File.Exists(Path.GetFullPath(outputPath!))) throw new IOException("Output file already exists.");
                    }
                    if(command=="neural-init")
                        WriteArtifact(SymphonyNeuralCheckpoint.Encode(network),outputPath);
                    else
                    {
                        var data=SymphonyNeuralData.Parse(ReadBoundedFile(ValidateInputPath(kernelInput!,".json"),1,SymphonyNeuralSpec.MaximumDataBytes),
                            spec,command!="neural-run");
                        if(command=="neural-train")
                        {
                            var report=network.Train(data);
                            WriteArtifact(SymphonyNeuralCheckpoint.Encode(network),outputPath);
                            WriteArtifact(SymphonyJson.Training(report),null);
                        }
                        else if(command=="neural-run")
                            WriteArtifact(SymphonyJson.Predictions(network.Predict(data)),outputPath);
                        else WriteArtifact(SymphonyJson.Evaluation(network.Evaluate(data)),outputPath);
                    }
                }
                else if (command == "resolve-route")
                {
                    if (syntax.Role != "agent") throw new FormatException("Routing requires an authored agent score.");
                    var result = SymphonyRouteRules.Resolve(syntax.Routes, routeText!);
                    WriteArtifact(SymphonyJson.Route(result), outputPath);
                }
            }
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or FormatException or InvalidOperationException or NotSupportedException)
        {
            Console.Error.WriteLine(exception is FormatException ? exception.Message :
                $"Symphony rejected the requested file or operation: {exception.Message}");
            return 65;
        }
    }

    private static SymphonyResourceProfile LoadProfile(string path) =>
        SymphonyResourceProfile.Parse(ReadBoundedFile(ValidateInputPath(path, ".json"), 1,
            SymphonyResourceProfile.MaximumProfileBytes));

    private static int UsageError()
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static string ValidateInputPath(string requestedPath, string extension)
    {
        if (string.IsNullOrWhiteSpace(requestedPath))
            throw new ArgumentException("An explicit file path is required.");
        var path = Path.GetFullPath(requestedPath);
        if (!string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Expected a {extension} file.");
        var attributes = File.GetAttributes(path);
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
            throw new IOException("Input must be a regular, non-reparse-point file.");
        return path;
    }

    private static void ValidateAgentModelBinding(SymphonySourceDocument agent, string? modelPath, SymphonyResourceProfile profile)
    {
        if (modelPath is null)
            throw new FormatException("Agent validation requires --model MODEL.fgsym.");
        var binding = agent.Body.Single(line => line.Stave is null && line.Tokens.Count == 2 &&
            line.Tokens[0].Equals("model", StringComparison.OrdinalIgnoreCase));
        var input = ValidateInputPath(modelPath, ".fgsym");
        var model = SymphonySourceParser01.Parse(ReadBoundedFile(input, 1, SymphonyLex01.MaxSourceBytes), profile);
        if (model.Role != "model" || model.State != "authored" ||
            !string.Equals(model.ScoreName, binding.Tokens[1], StringComparison.Ordinal))
            throw new FormatException("Agent model binding must match the supplied authored model score.");
    }

    private static byte[] ReadBoundedFile(string path, int minimumBytes, int maximumBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length < minimumBytes || stream.Length > maximumBytes)
            throw new IOException("Input size is outside its permitted bounds.");
        var payload = new byte[checked((int)stream.Length)];
        stream.ReadExactly(payload);
        if (stream.ReadByte() != -1)
            throw new IOException("Input changed while it was being read.");
        return payload;
    }

    private static void WriteArtifact(byte[] artifact, string? outputPath)
    {
        if (outputPath is null)
        {
            Console.OpenStandardOutput().Write(artifact);
            return;
        }
        using var output = new FileStream(Path.GetFullPath(outputPath), FileMode.CreateNew,
            FileAccess.Write, FileShare.None);
        output.Write(artifact);
        output.Flush();
    }
}
