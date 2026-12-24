#!/usr/bin/env python3
"""Public-profile and new CLI qualification. Fixture files are temporary."""
import json, pathlib, subprocess, sys, tempfile
exe = pathlib.Path(sys.argv[1]).resolve()
with tempfile.TemporaryDirectory(prefix="symphony-public-") as directory:
    root = pathlib.Path(directory)
    def cli(name, expected, *args):
        result = subprocess.run([str(exe), *map(str,args)], cwd=root, capture_output=True, timeout=30)
        assert result.returncode == expected, (name,result.returncode,result.stdout,result.stderr)
        print(f"PASS {name}")
        return result.stdout
    def source(name, body):
        path = root / name
        path.write_text(body+"\n", encoding="ascii")
        return path
    cli("profile_init", 0, "profile-init", "--output", "public.json")
    profile = json.loads((root/"public.json").read_text())
    assert profile["schema"] == 1
    assert profile["limits"]["context_tokens"] >= 32768
    cli("profile_validate", 0, "validate-profile", "public.json")
    cli("profile_no_overwrite",65,"profile-init","--output","public.json")
    model = source("Model.fgsym", """forge domain symph
comp 15
vers 4
role model
state authored
score PublicModel
tier strong
tokens custom 32768
pulse message 32000 tokens
vm memory_mib 4096
stave profile_limits
voice prompt_tokens 12000 context_tokens 24000 process_memory_mib 4096 tokenizer_vocabulary 32768
endstave
cadence eos
end""")
    cli("large_custom_model",0,"validate-source",model,"--profile","public.json")
    summary=json.loads(cli("analyze",0,"analyze-source",model,"--profile","public.json"))
    assert summary["score"]=="PublicModel" and summary["state"]=="authored" and summary["runnable"] is False
    assert summary["limits"]["prompt_tokens"]==12000 and summary["tokenProfile"]["vocabulary"]==32768
    profile["limits"]["prompt_tokens"]=10000
    (root/"smaller.json").write_text(json.dumps(profile))
    cli("custom_cap_rejected",65,"validate-source",model,"--profile","smaller.json")
    profile["limits"]["prompt_tokens"]=20000
    (root/"larger.json").write_text(json.dumps(profile))
    cli("custom_cap_accepted",0,"validate-source",model,"--profile","larger.json")
    profile["limits"]["message_tokens"]=100
    (root/"pulse.json").write_text(json.dumps(profile))
    cli("pulse_cap",65,"validate-source",model,"--profile","pulse.json")
    profile["limits"]["message_tokens"]=40000
    profile["limits"]["process_memory_mib"]=2048
    profile["limits"]["process_memory_bytes"]=2147483648
    (root/"ram.json").write_text(json.dumps(profile))
    cli("memory_cap",65,"validate-source",model,"--profile","ram.json")
    (root/"bytes.json").write_text(json.dumps({"schema":1,"limits":{"process_memory_bytes":2147483648}}))
    cli("byte_cap",65,"validate-source",model,"--profile","bytes.json")
    profile["limits"]["process_memory_mib"]=4096
    profile["limits"]["process_memory_bytes"]=4294967296
    profile["limits"]["tokenizer_vocabulary"]=16000
    (root/"vocab.json").write_text(json.dumps(profile))
    cli("vocabulary_cap",65,"validate-source",model,"--profile","vocab.json")
    profile["limits"]["unknown_key"]=1
    (root/"invalid.json").write_text(json.dumps(profile))
    cli("unknown_key",65,"validate-profile","invalid.json")
    del profile["limits"]["unknown_key"]
    profile["limits"]["gpu_usage_cap_percent"]=101
    (root/"percent.json").write_text(json.dumps(profile))
    cli("invalid_percent",65,"validate-profile","percent.json")
    duplicate=(root/"public.json").read_text().replace('"schema": 1','"schema": 1, "schema": 1')
    (root/"duplicate.json").write_text(duplicate)
    cli("duplicate_json_key",65,"validate-profile","duplicate.json")
    agent=source("Agent.fgsym", """forge domain symph
comp 15
vers 4
role agent
state authored
score PublicAgent
model PublicModel
stave routing
route builder reviewer build,compile review,test
route support - * -
endstave
cadence handoff
end""")
    cli("valid_route",0,"validate-source",agent,"--model",model)
    hit=json.loads(cli("route_match",0,"resolve-route",agent,"--model",model,"--text","BUILD and test"))
    assert hit["primary"]=="builder" and hit["secondary"]=="reviewer"
    hit=json.loads(cli("route_no_secondary",0,"resolve-route",agent,"--model",model,"--text","compile"))
    assert hit["primary"]=="builder" and hit["secondary"] is None
    hit=json.loads(cli("route_fallback",0,"resolve-route",agent,"--model",model,"--text","hello"))
    assert hit["primary"]=="support" and hit["secondary"] is None
    invalid=source("BadRoute.fgsym",agent.read_text().replace("route support - * -","route support - * -\nroute builder - compile -").strip())
    cli("unreachable_route",65,"validate-source",invalid,"--model",model)
    cli("route_missing_model",65,"resolve-route",agent,"--text","build")
    print("20 public-profile/operation tests passed.")
