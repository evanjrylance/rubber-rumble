"""body.bin (from BodyDump) -> ../character_body.npz"""
import os
import sys

import numpy as np

data = open(sys.argv[1], "rb").read()
count, skin, accent = np.frombuffer(data, "<i4", 3)
at = 12


def take(rows, kind, width):
    global at
    out = np.frombuffer(data, kind, rows * width, at).reshape(-1, width)
    at += rows * width * 4
    return out


v, n = take(count, "<f4", 3), take(count, "<f4", 3)
bones, weights = take(count, "<i4", 4), take(count, "<f4", 4)
f = take((skin + accent) // 3, "<i4", 3)
np.savez_compressed(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../character_body.npz"),
                    v=v, n=n, bones=bones.astype("u1"), weights=weights, f=f.astype("u2"), accent=np.arange(len(f)) >= skin // 3)
