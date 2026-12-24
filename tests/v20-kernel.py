#!/usr/bin/env python3
"""Exercise the actual standalone kernel CLI on both platforms."""
import json, math, pathlib, subprocess, sys, tempfile
exe = pathlib.Path(sys.argv[1]).resolve()

with tempfile.TemporaryDirectory(prefix="symphony-kernel-") as directory:
    root = pathlib.Path(directory)
    source = root / "Kernel.fgsym"
    inputs = root / "input.json"
    header = "forge domain symph\ncomp 15\nvers 5\nrole model\nstate prototype\nscore PublicKernel\ntier medium\nstave kernel\n"
    def run(lines, data, expected=0, validate=False):
        source.write_text(header + "\n".join(lines) + "\nendstave\nend\n", encoding="ascii")
        inputs.write_text(json.dumps(data), encoding="utf-8")
        args = ["validate-source", str(source)] if validate else ["run-kernel", str(source), "--input", str(inputs)]
        result = subprocess.run([str(exe), *args], cwd=root, capture_output=True, timeout=30)
        assert result.returncode == expected, (args, lines, result.returncode, result.stdout, result.stderr)
        return json.loads(result.stdout) if not validate and expected == 0 else None
    def close(actual, expected):
        assert len(actual) == len(expected), (actual, expected)
        assert all(math.isclose(a,b,rel_tol=2e-6,abs_tol=2e-6) for a,b in zip(actual,expected)), (actual,expected)
    cases = [
      ("ADD","x y", [2,-1,4],[1,3,2],[3,2,6]),
      ("SUBTRACT","x y",[2,-1,4],[1,3,2],[1,-4,2]),
      ("MULTIPLY","x y",[2,-1,4],[1,3,2],[2,-3,8]),
      ("DIVIDE","x y",[2,-1,4],[1,2,2],[2,-.5,2]),
      ("MAXIMUM","x y",[2,-1,4],[1,3,2],[2,3,4]),
      ("MINIMUM","x y",[2,-1,4],[1,3,2],[1,-1,2]),
      ("NEGATE","x",[2,-1,4],None,[-2,1,-4]),
      ("ABS","x",[2,-1,4],None,[2,1,4]),
      ("RELU","x",[2,-1,4],None,[2,0,4]),
      ("SQRT","x",[4,0,9],None,[2,0,3]),
      ("EXP","x",[0,1,-1],None,[1, math.e,1/math.e]),
      ("LOG","x",[1,math.e,math.e**2],None,[0,1,2]),
      ("SIGMOID","x",[-100,0,100],None,[0,.5,1]),
      ("TANH","x",[-1,0,1],None,[math.tanh(-1),0,math.tanh(1)]),
      ("SUM","x",[2,-1,4],None,[5]),
      ("MEAN","x",[2,-1,5],None,[2]),
      ("L2_NORM","x",[3,4],None,[5]),
      ("DOT","x y",[2,-1,4],[1,3,2],[7]),
      ("STABLE_SOFTMAX","x",[1000,1000,1000],None,[1/3]*3),
      ("GATHER","x y",[2,-1,4],[2,0,2],[4,2,4]),
      ("CROSS_ENTROPY","x y",[1000,1000],1,[math.log(2)]),
      ("ONE_HOT","x y",2,4,[0,0,1,0]),
    ]
    for op,args,x,y,expected in cases:
        decl = ["input x"] + (["input y"] if y is not None else [])
        data = {"x":x}
        if y is not None: data["y"]=y
        actual = run(decl+[f"equation z {op} {args}","emit z"],data)
        close(actual["z"],expected)
        print("PASS",op)
    # Broadcast, chaining and SIMD tails
    data=[float(i%11-5) for i in range(103)]
    result=run(["input x","constant c 2","constant lo -3","constant hi 3",
                "equation z MULTIPLY x c","equation clipped CLAMP z lo hi","emit clipped","emit z"],{"x":data})
    close(result["clipped"],[min(3,max(-3,a*2)) for a in data])
    close(result["z"],[a*2 for a in data])
    print("PASS CLAMP / scalar broadcast / chaining / tail")
    actual=run(["input a","input b","constant rows 2","constant inner 3","constant cols 2",
                "equation z MATMUL a b rows inner cols","emit z"],
               {"a":[1,2,3,4,5,6],"b":[7,8,9,10,11,12]})
    close(actual["z"],[58,64,139,154])
    print("PASS MATMUL rectangular")

    for lines,data in [
      (["input x","equation z DIVIDE x x","emit z"],{"x":[0]}),
      (["input x","equation z ADD x missing","emit z"],{"x":[1]}),
      (["input x","input y","equation z ADD x y","emit z"],{"x":[1,2],"y":[1,2,3]}),
      (["input x","emit x"],{"x":[1],"unexpected":1}),
      (["input x","emit x"],{"x":[]}),
      (["input x","emit x"],{}),
      (["input x","constant x 1","emit x"],{"x":[1]}),
      (["input x","equation z SQRT x","emit z"],{"x":[-1]}),
      (["input x","input y","equation z GATHER x y","emit z"],{"x":[1],"y":[1]}),
      (["input x","equation z UNKNOWN x","emit z"],{"x":[1]}),
      (["input x","emit x","emit x"],{"x":1}),
      (["input x","emit x"],{"x":float("inf")}),
      (["input x","emit x"],{"x":[0]*262145}),
    ]:
        run(lines,data,65)
    run(["input x","equation z ADD x missing","emit z"],{},65,validate=True)
    run(["input x","emit x"],{},0,validate=True)
    print("PASS negative cases and static validation")
