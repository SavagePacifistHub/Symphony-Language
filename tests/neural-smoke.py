#!/usr/bin/env python3
"""Train real small networks, verify checkpoint and inference through CLI."""
import json, math, pathlib, subprocess, sys, tempfile
exe=pathlib.Path(sys.argv[1]).resolve()

with tempfile.TemporaryDirectory(prefix="symphony-neural-") as td:
    root=pathlib.Path(td)
    header="forge domain symph\ncomp 15\nvers 5\nrole model\nstate prototype\nscore Neural\ntier medium\nstave neural\n"
    def source(name,lines):
        p=root/name;p.write_text(header+"\n".join(lines)+"\nendstave\nend\n",encoding="ascii");return p
    def data(name,value):
        p=root/name;p.write_text(json.dumps(value));return p
    def cli(code,*args):
        p=subprocess.run([str(exe),*map(str,args)],capture_output=True,timeout=60)
        assert p.returncode==code,(args,p.returncode,p.stdout,p.stderr)
        return json.loads(p.stdout) if p.stdout.strip() else None
    xor=source("xor.fgsym",["input 2","dense hidden 8 tanh","dense out 1 sigmoid","loss mse","optimizer adamw",
                          "learning_rate 0.03","weight_decay 0","batch 4","epochs 1000","seed 17","threads 2"])
    train=data("xor.json",{"inputs":[[0,0],[0,1],[1,0],[1,1]],"targets":[[0],[1],[1],[0]]})
    query=data("query.json",{"inputs":[[0,0],[0,1],[1,0],[1,1]]})
    init=root/"init.symn1"; learned=root/"learned.symn1"
    cli(0,"validate-source",xor)
    cli(0,"neural-init",xor,"--output",init)
    before=cli(0,"neural-run",xor,"--input",query,"--checkpoint",init)["outputs"]
    r=cli(0,"neural-train",xor,"--input",train,"--checkpoint",init,"--output",learned)
    assert r["finalLoss"] < .015 and r["finalLoss"] < r["initialLoss"]*.1 and r["steps"]==1000,r
    print("PASS XOR learning",r)
    after=cli(0,"neural-run",xor,"--input",query,"--checkpoint",learned)["outputs"]
    assert before!=after
    assert after[0][0]<.16 and after[1][0]>.84 and after[2][0]>.84 and after[3][0]<.16,after
    evaluate=cli(0,"neural-evaluate",xor,"--input",train,"--checkpoint",learned)
    assert math.isclose(evaluate["loss"],r["finalLoss"],abs_tol=1e-6)
    print("PASS inference and evaluation after reopening checkpoint")
    # Same training path resumed with persisted moments; no shuffling.
    shorter=source("half.fgsym",xor.read_text().split("stave neural\n",1)[1].split("\nendstave",1)[0].replace("epochs 1000","epochs 500").splitlines())
    half=root/"half.symn1"; resumed=root/"resumed.symn1"
    cli(0,"neural-train",shorter,"--input",train,"--checkpoint",init,"--output",half)
    rr=cli(0,"neural-train",shorter,"--input",train,"--checkpoint",half,"--output",resumed)
    assert rr["steps"]==1000 and learned.read_bytes()==resumed.read_bytes(),rr
    print("PASS exact split-run AdamW resume")
    multi=source("multi.fgsym",["input 2","dense out 3 softmax","loss cross_entropy","optimizer sgd",
                              "learning_rate 0.3","batch 3","epochs 400","seed 31"])
    dataset=data("multi.json",{"inputs":[[-1,-1],[0,1],[1,-1]],"targets":[[1,0,0],[0,1,0],[0,0,1]]})
    m=root/"multi.symn1"
    mr=cli(0,"neural-train",multi,"--input",dataset,"--output",m)
    ev=cli(0,"neural-evaluate",multi,"--input",dataset,"--checkpoint",m)
    assert mr["finalLoss"]<.07 and ev["accuracy"]==1, (mr,ev)
    print("PASS multiclass softmax + SGD")
    # Catches bad topology, loss, shape, corrupt state, unknown fields and overwrite.
    bad=source("bad.fgsym",["input 2","dense hidden 2 softmax","dense out 1 linear","loss mse","optimizer sgd","learning_rate 0.01"])
    cli(65,"validate-source",bad)
    cli(65,"neural-run",multi,"--input",query,"--checkpoint",learned)
    cli(65,"neural-init",xor,"--output",init)
    invalid=data("shape.json",{"inputs":[[0,0,0]],"targets":[[1]]})
    cli(65,"neural-train",xor,"--input",invalid,"--output",root/"bad.symn1")
    assert not (root/"bad.symn1").exists()
    corrupt=root/"corrupt.symn1"; raw=bytearray(learned.read_bytes());raw[len(raw)//2]^=1;corrupt.write_bytes(raw)
    cli(65,"neural-run",xor,"--input",query,"--checkpoint",corrupt)
    unknown=data("unknown.json",{"inputs":[[0,0]],"extra":1})
    cli(65,"neural-run",xor,"--input",unknown,"--checkpoint",learned)
    print("PASS rejection cases")
