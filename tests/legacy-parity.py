#!/usr/bin/env python3
"""Compare the public 0.1.53 executable and candidate on existing source contracts."""
import pathlib, subprocess, sys, tempfile, json
old,new=map(lambda p:pathlib.Path(p).resolve(),sys.argv[1:3])
with tempfile.TemporaryDirectory() as td:
    root=pathlib.Path(td)
    model=root/"model.fgsym"
    agent=root/"agent.fgsym"
    reserved=root/"reserved.fgsym"
    base=b"forge domain symph\ncomp 15\nvers 4\nrole model\nstate authored\nscore PublicModel\ntier strong\ntokens custom 32768\npulse message 12000 tokens\nvm memory_mib 4096\nstave profile_limits\nvoice process_memory_mib 4096\nendstave\ncadence eos\nend\n"
    agent.write_text("forge domain symph\ncomp 15\nvers 4\nrole agent\nstate authored\nscore Agent\nmodel PublicModel\nstave routing\nroute author reviewer cafe,research test,chat\nroute support - * -\nendstave\ncadence handoff\nend\n")
    reserved.write_text("forge domain symph\ncomp 15\nvers 2\nrole model\nstate reserved\nscore Reserve\ntier medium\nreserved_state implementation_pending\nstave profile_limits\nlimits prompt_tokens 5000\nendstave\nend\n")
    def check(*args):
        a,b=[subprocess.run([str(x),*map(str,args)],capture_output=True,timeout=30) for x in (old,new)]
        assert (a.returncode,a.stdout)==(b.returncode,b.stdout),(args,a.returncode,b.returncode,a.stdout,b.stdout,a.stderr,b.stderr)
    variants=[base,base.replace(b"\n",b"\r\n"),base.replace(b"\n",b"\r"),
              base.replace(b"forge domain symph",b"FORGE\nDOMAIN SYMPH"),
              b"# comment \xc5\x82\xc3\xb3d\xc5\xba\n"+base,b"\xef\xbb\xbf"+base,
              base.replace(b"tier strong",b"tier wrong"),base+b"\nend\n",
              base.replace(b"tier strong",b"tier \xff"),
              base.replace(b"tier strong",b"tier "+b"x"*129),
              base+b"#"+b"x"*4096, b"\n"*4097, b"\n"*4095+base,
              base.replace(b"cadence eos",b"CADENCE eos   # end"),base+b"\n"]
    for variant in variants:
        model.write_bytes(variant)
        for command in ["lex","validate-source","analyze-source"]: check(command,model)
    model.write_bytes(base)
    for t in ["CAFÉ and test","  café__chat  ","café---test", "research\t\tchat", "unmatched",
              "Łódź  café","\u00a0CAFE\u2003TEST", "cafe\u0301","\r\nresearch--chat"]:
        check("resolve-route",agent,"--model",model,"--text",t)
    check("compile-reserved",reserved)
    print("PASS 55 legacy parity cases (return code and exact output).")
