"""Crop the original static lighting to its model UVs after running Export original temple masonry guide."""
import os
from pathlib import Path
os.environ.setdefault("OPENCV_IO_ENABLE_OPENEXR", "1")
import cv2
import numpy as np

src=Path(__file__).resolve().parent
path, transform=(src/"Lightmap source.tmp").read_text().splitlines()
sx,sy,ox,oy=map(float,transform.split())
image=cv2.imread(str(src.parents[1]/"AztecTrials"/path),cv2.IMREAD_UNCHANGED)
if image is None or image.dtype!=np.float32: raise ValueError("Expected the original linear EXR lightmap")
h,w=image.shape[:2]
size=round(max(w*sx,h*sy))
y,x=np.mgrid[:size,:size]
u=(x+.5)/size
v=1-(y+.5)/size
rgb=cv2.remap(image[:,:,:3][:,:,::-1].copy(),np.float32((ox+u*sx)*w-.5),
              np.float32((1-oy-v*sy)*h-.5),cv2.INTER_LINEAR,borderMode=cv2.BORDER_REPLICATE)
np.savez_compressed(src/"Evening light.npz",rgb=np.float16(rgb))
print("Lighting crop",rgb.shape,"percentiles",np.percentile(rgb,[10,50,90,99]))
(src/"Lightmap source.tmp").unlink()
