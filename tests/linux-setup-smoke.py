#!/usr/bin/env python3
"""Qualification of the packaged Linux installer; fixtures are generated temporarily."""
import hashlib
import pathlib
import subprocess
import sys
import tempfile

installer = pathlib.Path(sys.argv[1]).resolve()
with tempfile.TemporaryDirectory(prefix="symphony-qualification-") as workdir:
    root = pathlib.Path(workdir)
    prefix = root / "install path"
    occupied = root / "occupied"
    (occupied / "bin").mkdir(parents=True)
    (occupied / "bin" / "symphony").write_text("unrelated")
    def run(name, args, expected, cwd=root):
        result = subprocess.run([str(x) for x in args], cwd=cwd,
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
        if result.returncode != expected:
            raise RuntimeError(f"{name}: expected {expected}, got {result.returncode}: {result.stderr!r}")
        print(f"PASS {name} ({result.returncode})")
        return result.stdout
    def setup(name, target, expected, *args):
        return run(name, ["sh", installer, "--prefix", target, *args], expected)
    setup("occupied", occupied, 1)
    assert (occupied / "bin" / "symphony").read_text() == "unrelated"
    setup("install", prefix, 0)
    exe = prefix / "bin" / "symphony"
    one = root / "one path"
    other = root / "other path"
    one.mkdir(); other.mkdir()
    source = one / "Probe.fgsym"
    source.write_text("\n".join(["forge domain symph","comp 15","vers 2","role model","state reserved","score Probe","tier strongest","reserved_state unavailable_until_architecture_runtime_and_qualification_exist","stave profile_limits","limits prompt_tokens 800 result_tokens 300","endstave","end"])+"\n", encoding="ascii")
    model = other / "Authored.fgsym"
    model.write_text("\n".join(["forge domain symph","comp 15","vers 3","role model","state authored","score ExampleModel","tier very_light","tokens bpe8192 8192","pulse message 100 tokens","vm memory_mib 32","stave profile_limits","voice process_memory_mib 32","endstave","cadence eos","end"])+"\n", encoding="ascii")
    agent = one / "Agent.fgsym"
    agent.write_text("\n".join(["forge domain symph","comp 15","vers 3","role agent","state authored","score ExampleAgent","model ExampleModel","cadence handoff","end"])+"\n", encoding="ascii")
    (root / "Invalid.fgsym").write_text(source.read_text().replace("tier strongest","tier invalid"))
    (root / "Wrong.fgsym").write_text(model.read_text().replace("score ExampleModel","score DifferentModel"))
    (root / "InvalidUtf8.fgsym").write_bytes(b"\xff\xfe")
    (root / "Invalid.symp1").write_bytes(bytes(64))
    (root / "wrong.txt").write_text(source.read_text())
    def cli(name, expected, *args):
        return run(name, [exe,*args], expected)
    assert cli("version",0,"--version").strip() == b"Symphony 0.1.53"
    cli("help",0,"--help")
    cli("lex_relative",0,"lex","one path/Probe.fgsym","--output","Probe.symt1")
    cli("validate_absolute",0,"validate-source",source)
    cli("compile",0,"compile-reserved",source,"--output","Probe.symp1")
    assert hashlib.sha256((root/"Probe.symp1").read_bytes()).hexdigest().upper() == "A6B642F9BCF144B32DB59431DCA92AFDD46E51A8DBA521D2503AB0F9F0ED9C68"
    cli("inspect",0,"inspect","Probe.symp1","--output","Response.bin")
    assert (root/"Response.bin").stat().st_size == 16
    cli("authored",0,"validate-source",model)
    cli("agent_explicit",0,"validate-source",agent,"--model",model)
    cli("agent_model_missing",65,"validate-source",agent)
    cli("agent_model_wrong",65,"validate-source",agent,"--model","Wrong.fgsym")
    cli("agent_model_reserved",65,"validate-source",agent,"--model",source)
    cli("invalid_tier",65,"validate-source","Invalid.fgsym")
    cli("invalid_utf8",65,"lex","InvalidUtf8.fgsym","--output","Invalid.symt1")
    cli("invalid_plan",65,"inspect","Invalid.symp1","--output","BadResponse.bin")
    cli("extension",65,"validate-source","wrong.txt")
    cli("output_existing",65,"lex",source,"--output","Probe.symt1")
    cli("flags",2,"lex",source,"--model",model)
    (prefix / "share" / "symphony" / ".symphony-install").write_text("Symphony 0.1.52 installer\n")
    setup("reinstall",prefix,0)
    (prefix / "share" / "symphony" / "user.txt").write_text("preserve")
    setup("uninstall",prefix,0,"--uninstall")
    assert not exe.exists()
    assert (prefix / "share" / "symphony" / "user.txt").read_text() == "preserve"
    setup("missing",prefix,1,"--uninstall")
    print("5/5 installer tests and 17/17 CLI tests passed.")
