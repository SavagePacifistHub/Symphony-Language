#!/usr/bin/env python3
"""Check JIT / AOT interoperability without assuming bit-identical SIMD reductions."""
import json, math, pathlib, subprocess, sys, tempfile
jit,aot=[pathlib.Path(x).resolve() for x in sys.argv[1:3]]
with tempfile.TemporaryDirectory() as tmp:
    root=pathlib.Path(tmp)
    model=root/"model.fgsym"
    model.write_text("""forge domain symph
comp 15
vers 5
role model
state prototype
score Interop
tier medium
stave neural
input 3
dense hidden 17 relu
dense output 2 softmax
loss cross_entropy
optimizer adamw
learning_rate 0.02
batch 2
epochs 30
seed 41
endstave
end
""")
    data=root/"data.json";query=root/"query.json"
    xs=[[1,0,1],[0,1,1],[1,1,0],[0,0,1]]
    data.write_text(json.dumps({"inputs":xs,"targets":[[1,0],[0,1],[1,0],[0,1]]}))
    query.write_text(json.dumps({"inputs":xs}))
    def run(exe,*args):
        p=subprocess.run([str(exe),*map(str,args)],capture_output=True,timeout=60)
        assert p.returncode==0,(args,p.returncode,p.stderr)
        return json.loads(p.stdout) if p.stdout.strip() else None
    assert run(jit,"--runtime-info")["runtime"]=="JIT"
    assert run(aot,"--runtime-info")["runtime"]=="AOT"
    for trainer,reader,name in [(jit,aot,"jit"),(aot,jit,"aot")]:
        weights=root/(name+".symn1")
        run(trainer,"neural-train",model,"--input",data,"--output",weights)
        aa=run(trainer,"neural-run",model,"--input",query,"--checkpoint",weights)["outputs"]
        bb=run(reader,"neural-run",model,"--input",query,"--checkpoint",weights)["outputs"]
        assert all(math.isclose(x,y,rel_tol=1e-4,abs_tol=1e-5) for a,b in zip(aa,bb) for x,y in zip(a,b)),(aa,bb)
    print("PASS JIT/AOT checkpoint interoperability in both directions")
