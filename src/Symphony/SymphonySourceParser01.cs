using System.Buffers.Binary;
using System.Text;

namespace Symphony.Language;

/// <summary>Parses canonical score structure and validates core model and agent declarations.</summary>
public static class SymphonySourceParser01
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly HashSet<string> KnownDeclarationKeywords = new(StringComparer.Ordinal)
    {
        "model", "tier", "tokens", "pulse", "vm", "voice", "tensor", "equation", "motif", "chord",
        "memory", "limits", "scratch", "reserved_state", "hush", "practice", "cadence", "guide", "route",
        "active_agents_per_role", "agent_context", "agent_memory", "agent_output", "agent_revisions",
        "agent_tools", "context_tail", "coordinator_finalize", "failure", "memory_namespace", "mode",
        "model_access", "network", "permission_denied", "permission_modes", "permission_profile",
        "preempt_at", "project_access", "project_delete", "project_move", "project_path", "project_write",
        "registered_count", "restart", "result", "role_family_count", "role_memory", "shared_model",
        "task_journal", "task_restart", "task_tool_budget", "tool_dispatch", "tool_result", "tool_result_size",
        "training_memory", "workspace", "workspace_context", "workspace_entry", "workspace_flush"
    };
    private static readonly HashSet<string> ModelStaves = new(StringComparer.OrdinalIgnoreCase)
    {
        "tokenizer", "network", "inference", "practice", "memory", "checkpoint", "profile_limits",
        "behavior", "diagnostics", "knowledge", "output_safety", "resources", "tool_api", "architecture"
    };
    private static readonly HashSet<string> AgentStaves = new(StringComparer.OrdinalIgnoreCase)
    {
        "listen", "perceive", "decide", "perform", "registry", "role_guidance", "routing", "scheduler"
    };
    private static readonly HashSet<string> StaveOnlyDeclarations = new(StringComparer.OrdinalIgnoreCase)
    {
        "voice", "tensor", "equation", "motif", "chord", "scratch"
    };
    private static readonly Dictionary<string, string> TokenProfileVocabulary = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bpe8192"] = "8192",
        ["bpe512"] = "512",
        ["sixbit_64"] = "64"
    };

    /// <summary>Validates the common score header, block structure and core role-specific fields.</summary>
    public static SymphonySourceDocument Parse(ReadOnlySpan<byte> source, SymphonyResourceProfile? profile = null)
    {
        profile ??= SymphonyResourceProfile.Default;
        var lexical = SymphonyLex01.Encode(source);
        var records = ReadLexicalRecords(lexical);
        var index = 0;

        if (index < records.Count && IsRecord(records[index], "forge", "domain", "symph"))
        {
            index++;
        }
        else if (index + 1 < records.Count && IsRecord(records[index], "forge") &&
                 IsRecord(records[index + 1], "domain", "symph"))
        {
            index += 2;
        }
        else
        {
            throw At(records.Count > 0 ? records[0] : new SymphonySourceLine(1, [], null),
                "expected 'forge domain symph' or the two-line Forge/domain header");
        }

        RequireRecord(records, ref index, "comp", "15");
        if (index >= records.Count || records[index].Tokens.Count != 2 ||
            !EqualsToken(records[index].Tokens[0], "vers") || records[index].Tokens[1].Length != 1 ||
            records[index].Tokens[1][0] is < '1' or > '9')
            throw At(index < records.Count ? records[index] : new SymphonySourceLine(1, [], null),
                "source version must be one digit from 1 to 9");
        var version = records[index++].Tokens[1][0] - '0';

        if (index >= records.Count || records[index].Tokens.Count != 2 ||
            !EqualsToken(records[index].Tokens[0], "role") ||
            !(EqualsToken(records[index].Tokens[1], "model") || EqualsToken(records[index].Tokens[1], "agent")))
            throw At(index < records.Count ? records[index] : new SymphonySourceLine(1, [], null),
                "role must be model or agent");
        var role = records[index++].Tokens[1].ToLowerInvariant();

        if (index >= records.Count || records[index].Tokens.Count != 2 ||
            !EqualsToken(records[index].Tokens[0], "state"))
            throw At(index < records.Count ? records[index] : new SymphonySourceLine(1, [], null),
                "score state is missing");
        var state = records[index++].Tokens[1].ToLowerInvariant();
        if ((role == "model" && state is not ("authored" or "reserved" or "prototype")) ||
            (role == "agent" && state != "authored"))
            throw At(records[index - 1], "state is not permitted for this score role");

        if (index >= records.Count || records[index].Tokens.Count != 2 ||
            !EqualsToken(records[index].Tokens[0], "score"))
            throw At(index < records.Count ? records[index] : new SymphonySourceLine(1, [], null),
                "score name is missing");
        var scoreName = records[index++].Tokens[1];
        if (!IsSafeNameToken(scoreName))
            throw At(records[index - 1], "score name must be one safe token of at most 64 bytes");

        var body = new List<SymphonySourceLine>(records.Count - index);
        var staveNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var voiceCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string? activeStave = null;
        var ended = false;
        var tensorCount = 0;
        var motifCount = 0;
        for (; index < records.Count; index++)
        {
            var record = records[index];
            var tokens = record.Tokens;
            var lineStave = activeStave;
            if (ended)
                throw At(record, "declaration appears after the final end");

            if (EqualsToken(tokens[0], "stave"))
            {
                if (tokens.Count != 2 || activeStave is not null)
                    throw At(record, "staves must have one name and cannot nest");
                if (staveNames.Count >= 32)
                    throw At(record, "score exceeds the 32 stave limit");
                var allowedStaves = role == "model" ? ModelStaves : AgentStaves;
                if (!allowedStaves.Contains(tokens[1]))
                    throw At(record, $"stave '{tokens[1]}' is not declared for role {role}");
                if (!staveNames.Add(tokens[1]))
                    throw At(record, "stave name is duplicated");
                activeStave = tokens[1];
                lineStave = activeStave;
            }
            else if (EqualsToken(tokens[0], "endstave"))
            {
                if (tokens.Count != 1 || activeStave is null)
                    throw At(record, "endstave must close exactly one open stave");
                lineStave = activeStave;
                activeStave = null;
            }
            else if (EqualsToken(tokens[0], "end"))
            {
                if (tokens.Count != 1 || activeStave is not null)
                    throw At(record, "end must be one token outside every stave");
                ended = true;
            }
            else
            {
                if (!KnownDeclarationKeywords.Contains(tokens[0]))
                    throw At(record, $"unknown Symphony declaration '{tokens[0]}'");
                if (activeStave is null && StaveOnlyDeclarations.Contains(tokens[0]))
                    throw At(record, $"'{tokens[0]}' declarations must appear inside a stave");
                if (tokens[0] == "voice" && activeStave is not null)
                {
                    voiceCounts.TryGetValue(activeStave, out var voiceCount);
                    if (voiceCount >= 256)
                        throw At(record, "stave exceeds the 256 voice declaration limit");
                    voiceCounts[activeStave] = voiceCount + 1;
                }
                else if (tokens[0] == "tensor" && ++tensorCount > 256)
                {
                    throw At(record, "score exceeds the 256 tensor declaration limit");
                }
                else if (tokens[0] == "motif" && ++motifCount > 64)
                {
                    throw At(record, "score exceeds the 64 motif declaration limit");
                }
            }

            body.Add(new SymphonySourceLine(record.Line, tokens, lineStave));
        }

        if (activeStave is not null || !ended)
            throw new FormatException("Symphony score must close every stave and end with one final 'end'.");

        ValidateModelHeaderDeclarations(role, state, body, profile);
        if (role == "model")
        {
            _ = SymphonyModelProfileLimits01.Validate(body, state, profile);
            if (state == "authored")
                ValidateAuthoredCrossFieldLimits(body);
        }
        return new SymphonySourceDocument(version, role, state, scoreName, Array.AsReadOnly(body.ToArray()));
    }

    private static void ValidateModelHeaderDeclarations(
        string role, string state, IReadOnlyList<SymphonySourceLine> body, SymphonyResourceProfile profile)
    {
        if (role != "model")
        {
            foreach (var forbidden in new[] { "tier", "tokens", "pulse", "vm" })
            {
                var invalid = body.FirstOrDefault(line => line.Tokens.Count > 0 &&
                    EqualsToken(line.Tokens[0], forbidden));
                if (invalid is not null)
                    throw At(invalid, $"agent scores cannot declare '{forbidden}'; the bound model provides it");
            }
            var reservedReason = body.FirstOrDefault(line => line.Tokens.Count > 0 &&
                EqualsToken(line.Tokens[0], "reserved_state"));
            if (reservedReason is not null)
                throw At(reservedReason, "agent scores cannot declare a reserved-model reason");
            var modelDeclarations = body.Where(line => line.Tokens.Count > 0 &&
                EqualsToken(line.Tokens[0], "model")).ToArray();
            var nestedBinding = modelDeclarations.FirstOrDefault(line => line.Stave is not null);
            if (nestedBinding is not null)
                throw At(nestedBinding, "agent model binding must appear outside staves");
            if (modelDeclarations.Length != 1 || modelDeclarations[0].Tokens.Count != 2 ||
                !IsSafeNameToken(modelDeclarations[0].Tokens[1]))
                throw At(modelDeclarations.FirstOrDefault() ?? new SymphonySourceLine(1, [], null),
                    "agent score must bind exactly one shared model");
            foreach (var voice in body.Where(line => line.Tokens.Count > 0 &&
                         EqualsToken(line.Tokens[0], "voice")))
            {
                if (voice.Tokens.Count < 2 || !SymphonyVoiceVocabulary01.IsRegisteredAgentFamily(voice.Tokens[1]))
                    throw At(voice, "agent voice must begin with a registered voice family");
            }
            _ = SymphonyRouteRules.Parse(body);
            ValidateTerminalCadence(body, required: true);
            return;
        }

        var route = body.FirstOrDefault(line => EqualsToken(line.Tokens[0], "route"));
        if (route is not null)
            throw At(route, "route is valid only in an agent routing stave");
        var misplaced = body.FirstOrDefault(line => line.Stave is not null && line.Tokens.Count > 0 &&
            (EqualsToken(line.Tokens[0], "tier") || EqualsToken(line.Tokens[0], "tokens") ||
             EqualsToken(line.Tokens[0], "pulse") || EqualsToken(line.Tokens[0], "vm") ||
             EqualsToken(line.Tokens[0], "cadence")));
        if (misplaced is not null)
            throw At(misplaced, "tier, tokens and cadence declarations must appear outside staves");

        var modelBindings = body.FirstOrDefault(line => line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "model"));
        if (modelBindings is not null)
            throw At(modelBindings, "model scores cannot bind another model inside or outside staves");

        var reservedReasons = body.Where(line => line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "reserved_state")).ToArray();
        if (state != "reserved" && reservedReasons.Length > 0)
            throw At(reservedReasons[0], "reserved_state is only valid for reserved model scores");

        var tiers = body.Where(line => line.Stave is null && line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "tier")).ToArray();
        if (tiers.Length != 1 || tiers[0].Tokens.Count != 2 || !IsModelTier(tiers[0].Tokens[1]))
            throw At(tiers.FirstOrDefault() ?? new SymphonySourceLine(1, [], null),
                "model score must declare exactly one supported tier");

        var tokenProfiles = body.Where(line => line.Stave is null && line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "tokens")).ToArray();
        if (tokenProfiles.Length > 1 || (state == "authored" && tokenProfiles.Length != 1))
            throw At(tokenProfiles.FirstOrDefault() ?? new SymphonySourceLine(1, [], null),
                "authored models require exactly one token profile declaration");

        if (tokenProfiles.Length == 1)
        {
            var tokenLine = tokenProfiles[0];
            if (tokenLine.Tokens.Count != 3 ||
                !TryPositiveInteger(tokenLine.Tokens[2], out var vocabulary) ||
                vocabulary > profile.Maximum("tokenizer_vocabulary") ||
                (!EqualsToken(tokenLine.Tokens[1], "custom") &&
                    (!TokenProfileVocabulary.TryGetValue(tokenLine.Tokens[1], out var expectedVocabulary) ||
                     tokenLine.Tokens[2] != expectedVocabulary)))
                throw At(tokenLine, "token profile name and positive vocabulary size do not match the public profile");
        }

        var pulses = body.Where(line => line.Stave is null && line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "pulse")).ToArray();
        var virtualMemory = body.Where(line => line.Stave is null && line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "vm")).ToArray();
        var coreFieldsRequired = state == "authored";
        if (pulses.Length > 1 || (coreFieldsRequired && pulses.Length != 1))
            throw At(pulses.FirstOrDefault() ?? new SymphonySourceLine(1, [], null),
                "authored models require one pulse declaration");
        if (virtualMemory.Length > 1 || (coreFieldsRequired && virtualMemory.Length != 1))
            throw At(virtualMemory.FirstOrDefault() ?? new SymphonySourceLine(1, [], null),
                "authored models require one virtual-memory declaration");
        if (pulses.Length == 1 && !IsBoundedPositiveDeclaration(pulses[0], "message", "tokens", profile.Maximum("message_tokens")))
            throw At(pulses[0], "pulse syntax is 'pulse message POSITIVE_INTEGER tokens' within the message limit");
        if (virtualMemory.Length == 1 && !IsBoundedPositiveDeclaration(virtualMemory[0], "memory_mib", null, Math.Min(profile.Maximum("process_memory_mib"), profile.Maximum("process_memory_bytes") / 1_048_576)))
            throw At(virtualMemory[0], "vm syntax is 'vm memory_mib POSITIVE_INTEGER' within the memory limit");

        ValidateTerminalCadence(body, required: state == "authored");
        if (state == "reserved")
            ValidateReservedModelBody(body);
    }

    private static void ValidateReservedModelBody(IReadOnlyList<SymphonySourceLine> body)
    {
        var staveCount = 0;
        var reasons = new List<SymphonySourceLine>();
        foreach (var line in body)
        {
            if (line.Tokens.Count == 0)
                continue;

            var keyword = line.Tokens[0];
            if (line.Stave is not null)
            {
                if (EqualsToken(keyword, "stave"))
                {
                    staveCount++;
                    if (line.Tokens.Count != 2 || !EqualsToken(line.Tokens[1], "profile_limits"))
                        throw At(line, "reserved models may declare profile_limits only");
                }
                else if (!EqualsToken(keyword, "endstave") && !EqualsToken(keyword, "limits"))
                {
                    throw At(line, "reserved models cannot contain executable stave declarations");
                }
                continue;
            }

            if (EqualsToken(keyword, "tier") || EqualsToken(keyword, "end"))
                continue;
            if (EqualsToken(keyword, "stave"))
            {
                staveCount++;
                if (line.Tokens.Count != 2 || !EqualsToken(line.Tokens[1], "profile_limits"))
                    throw At(line, "reserved models may declare profile_limits only");
                continue;
            }
            if (EqualsToken(keyword, "reserved_state"))
            {
                reasons.Add(line);
                if (line.Tokens.Count != 2 || Encoding.UTF8.GetByteCount(line.Tokens[1]) > 128 ||
                    !line.Tokens[1].All(IsReservedReasonCharacter))
                    throw At(line, "reserved_state must be one identifier token of at most 128 bytes");
                continue;
            }
            throw At(line, "reserved models cannot contain executable declarations");
        }

        if (staveCount != 1 || reasons.Count != 1)
            throw At(body.FirstOrDefault() ?? new SymphonySourceLine(1, [], null),
                "reserved models require one profile_limits stave and one reserved_state reason");
    }

    private static bool IsReservedReasonCharacter(char character) =>
        character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';

    private static bool IsSafeNameToken(string value)
    {
        var bytes = Encoding.UTF8.GetByteCount(value);
        return bytes is >= 1 and <= 64 && value is not ("." or "..") &&
            !value.Any(character => char.IsControl(character) || char.IsWhiteSpace(character) ||
                character is '/' or '\\' or ':');
    }

    private static bool IsBoundedPositiveDeclaration(
        SymphonySourceLine line, string field, string? unit, long maximum)
    {
        var expectedCount = unit is null ? 3 : 4;
        if (line.Tokens.Count != expectedCount || !EqualsToken(line.Tokens[1], field) ||
            (unit is not null && !EqualsToken(line.Tokens[3], unit)))
            return false;
        var value = line.Tokens[2];
        return TryPositiveInteger(value, out var parsed) && parsed <= maximum;
    }

    private static bool TryPositiveInteger(string value, out long parsed)
    {
        parsed = 0;
        return value.Length is > 0 and <= 64 && value.All(c => c is >= '0' and <= '9') &&
            long.TryParse(value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out parsed) && parsed > 0;
    }

    private static void ValidateAuthoredCrossFieldLimits(IReadOnlyList<SymphonySourceLine> body)
    {
        var vm = body.Single(line => line.Stave is null && line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "vm"));
        var vmMemoryMiB = long.Parse(vm.Tokens[2], System.Globalization.CultureInfo.InvariantCulture);

        if (SymphonyModelProfileLimits01.TryGetPositiveInteger(body, "authored", "process_memory_mib", out var profileMemoryMiB) &&
            profileMemoryMiB != vmMemoryMiB)
            throw At(vm, "vm memory_mib must match profile limit process_memory_mib");

        if (SymphonyModelProfileLimits01.TryGetPositiveInteger(body, "authored", "process_memory_bytes", out var profileMemoryBytes) &&
            profileMemoryBytes != vmMemoryMiB * 1024 * 1024)
            throw At(vm, "profile limit process_memory_bytes must match vm memory_mib converted to bytes");

        var tokenProfile = body.Single(line => line.Stave is null && line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "tokens"));
        var vocabulary = long.Parse(tokenProfile.Tokens[2], System.Globalization.CultureInfo.InvariantCulture);
        if (SymphonyModelProfileLimits01.TryGetPositiveInteger(body, "authored", "tokenizer_vocabulary", out var declaredVocabulary) &&
            declaredVocabulary != vocabulary)
            throw At(tokenProfile, "tokens vocabulary size must match profile limit tokenizer_vocabulary");
    }

    private static void ValidateTerminalCadence(IReadOnlyList<SymphonySourceLine> body, bool required)
    {
        var cadences = body.Where(line => line.Stave is null && line.Tokens.Count > 0 &&
            EqualsToken(line.Tokens[0], "cadence")).ToArray();
        if (cadences.Length == 0 && !required)
            return;
        if (cadences.Length != 1 || cadences[0].Tokens.Count < 2 ||
            !(EqualsToken(cadences[0].Tokens[1], "eos") || EqualsToken(cadences[0].Tokens[1], "handoff")))
            throw At(cadences.FirstOrDefault() ?? new SymphonySourceLine(1, [], null),
                "score requires one supported terminal cadence");

        var cadenceIndex = -1;
        for (var index = 0; index < body.Count; index++)
        {
            if (ReferenceEquals(body[index], cadences[0]))
            {
                cadenceIndex = index;
                break;
            }
        }
        if (cadenceIndex != body.Count - 2)
            throw At(cadences[0], "cadence must be the final declaration before end");
    }

    private static bool IsModelTier(string value) =>
        value.Equals("strongest", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("strong", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("medium", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("weak", StringComparison.OrdinalIgnoreCase) ||
        value.Equals("very_light", StringComparison.OrdinalIgnoreCase);

    private static List<SymphonySourceLine> ReadLexicalRecords(ReadOnlySpan<byte> artifact)
    {
        if (artifact.Length < SymphonyLex01.HeaderBytes ||
            !artifact[..8].SequenceEqual("SYMT1\0\0\0"u8))
            throw new FormatException("Symphony lexer returned an invalid SYMT1 stream.");

        var count = BinaryPrimitives.ReadUInt32LittleEndian(artifact[16..]);
        var declaredBytes = BinaryPrimitives.ReadUInt32LittleEndian(artifact[20..]);
        if (declaredBytes != artifact.Length - SymphonyLex01.HeaderBytes)
            throw new FormatException("Symphony SYMT1 body length is inconsistent.");

        var records = new List<SymphonySourceLine>(checked((int)count));
        var offset = SymphonyLex01.HeaderBytes;
        for (var recordIndex = 0u; recordIndex < count; recordIndex++)
        {
            if (artifact.Length - offset < 4)
                throw new FormatException("Symphony SYMT1 record header is truncated.");
            var line = BinaryPrimitives.ReadUInt16LittleEndian(artifact[offset..]);
            var tokenCount = BinaryPrimitives.ReadUInt16LittleEndian(artifact[(offset + 2)..]);
            offset += 4;
            if (tokenCount == 0)
                throw new FormatException("Symphony SYMT1 records must contain at least one token.");

            var tokens = new string[tokenCount];
            for (var tokenIndex = 0; tokenIndex < tokenCount; tokenIndex++)
            {
                if (artifact.Length - offset < 2)
                    throw new FormatException("Symphony SYMT1 token length is truncated.");
                var tokenBytes = BinaryPrimitives.ReadUInt16LittleEndian(artifact[offset..]);
                offset += 2;
                if (tokenBytes == 0 || tokenBytes > artifact.Length - offset)
                    throw new FormatException("Symphony SYMT1 token length is invalid.");
                tokens[tokenIndex] = StrictUtf8.GetString(artifact.Slice(offset, tokenBytes));
                offset += tokenBytes;
            }
            records.Add(new SymphonySourceLine(line, Array.AsReadOnly(tokens), null));
        }

        if (offset != artifact.Length)
            throw new FormatException("Symphony SYMT1 stream has trailing bytes.");
        return records;
    }

    private static bool IsRecord(SymphonySourceLine record, params string[] expected) =>
        record.Tokens.Count == expected.Length &&
        record.Tokens.Zip(expected).All(pair => EqualsToken(pair.First, pair.Second));

    private static bool EqualsToken(string actual, string expected) =>
        actual.Equals(expected, StringComparison.OrdinalIgnoreCase);

    private static void RequireRecord(IReadOnlyList<SymphonySourceLine> records, ref int index,
        params string[] expected)
    {
        if (index >= records.Count || !IsRecord(records[index], expected))
            throw At(index < records.Count ? records[index] : new SymphonySourceLine(1, [], null),
                $"expected '{string.Join(' ', expected)}' in the score header");
        index++;
    }

    private static FormatException At(SymphonySourceLine record, string message) =>
        new($"Symphony line {record.Line}: {message}.");
}

public sealed record SymphonySourceDocument(
    int Version,
    string Role,
    string State,
    string ScoreName,
    IReadOnlyList<SymphonySourceLine> Body);

public sealed record SymphonySourceLine(int Line, IReadOnlyList<string> Tokens, string? Stave);
