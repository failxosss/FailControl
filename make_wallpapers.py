"""Original looping generative artwork, no external images or assets."""
from pathlib import Path
import math, numpy as np, subprocess, concurrent.futures
from PIL import Image,ImageDraw
W,H,FPS,SECONDS=960,540,20,6
out=Path(__file__).parent/'src'/'Wallpapers'
out.mkdir(parents=True,exist_ok=True)
y,x=np.mgrid[-1:1:complex(H),-1.7778:1.7778:complex(W)].astype(np.float32)
r=np.sqrt(x*x+y*y); ang=np.arctan2(y,x)
palette=[
('aurora','Aurora', '#a28bff',(17,12,39),(88,55,180),(66,222,204),'waves'),
('ocean','Deep Ocean','#4bd9f3',(4,17,35),(16,100,159),(46,224,237),'waves'),
('ember','Ember','#ff8c59',(26,9,22),(147,38,61),(255,145,57),'waves'),
('sakura','Sakura Mist','#ed9aca',(30,16,40),(143,66,119),(255,179,194),'waves'),
('cosmos','Cosmic Halo','#998cff',(5,9,29),(74,38,162),(135,172,255),'ring'),
('solstice','Golden Eclipse','#ffbc64',(20,10,16),(151,64,28),(255,216,124),'ring'),
('grid','Neon Horizon','#ad8fff',(13,10,35),(85,39,170),(67,214,238),'grid'),
('glacier','Glacier','#7ad9ff',(7,21,34),(44,114,142),(176,240,255),'rays'),
('forest','Emerald Drift','#72e6ba',(6,25,25),(17,104,75),(109,237,157),'rays'),
('stars','Midnight Stars','#c6d6ff',(9,12,30),(38,53,112),(162,181,255),'stars'),
]
def render(i):
    key, name, _, base, col, highlight, mode=palette[i]
    file=out/(key+'.mp4'); thumb=out/(key+'.png')
    rng=np.random.default_rng(128+i)
    stars=np.stack([rng.uniform(-1.78,1.78,80),rng.uniform(-1,1,80),rng.uniform(.4,1,80),rng.uniform(0,2*np.pi,80)],axis=1)
    base=np.array(base,dtype=np.float32); col=np.array(col,dtype=np.float32); hi=np.array(highlight,dtype=np.float32)
    def frame(t):
        vignette=np.clip(1-r*.33,.15,1)
        if mode=='waves':
            a=y-.27*np.sin(2.1*x+t)-.12*np.cos(3.6*x-t)
            b=y+.38-.25*np.sin(1.7*x-t+.9)-.13*np.cos(4*x+t)
            ribbon=np.exp(-np.abs(a)*4.3)*(0.48+0.32*np.sin(3*x+t))
            ribbon2=np.exp(-np.abs(b)*8)*(.3+.23*np.cos(x*3.1-t))
            glow=.4*np.exp(-((x+.4*np.cos(t))**2+(y+.2*np.sin(t))**2)*1.5)
            rgb=base+col*(glow+ribbon*.9)[...,None]+hi*(ribbon2*.68)[...,None]
            edge=np.exp(-np.abs(a)*30)*.22
            rgb+=hi*edge[...,None]
        elif mode=='ring':
            cx=.10*np.sin(t);cy=.06*np.cos(t)
            q=np.sqrt((x-cx)**2+(y-cy)**2);a=np.arctan2(y-cy,x-cx)
            orb=.58+.025*np.sin(5*a+t)
            ring=np.exp(-(q-orb)**2*125)
            plasma=(.55+.45*np.cos(a*4+t))
            glow=np.exp(-(q-orb)**2*10)
            shadow=np.clip((q-orb+.06)*12,0,1)
            rgb=(base+col*(.24*glow+ring*.5*plasma)[...,None]+hi*(ring*.65*plasma)[...,None])*shadow[...,None]+base*.38
        elif mode=='grid':
            horiz=np.clip((y+.1)*4,0,1)
            denom=np.maximum(.035,y+.12)
            gx=x/denom*1.35; gy=1/denom*1.05
            line1=np.exp(-(np.sin(gx*4.2)**2)*35)
            line2=np.exp(-(np.sin(gy*1.6+t)**2)*42)
            grid=(line1*.44+line2*.35)*horiz*np.clip(denom,0,1)
            glow=np.exp(-(y+.13)**2*20)*np.exp(-x*x*.7)
            sun=np.exp(-((x-.22)**2+(y+.36)**2)*24)*.46
            rgb=base+col*(glow*.55+sun)[...,None]+hi*grid[...,None]
        elif mode=='rays':
            q=2.2*x+3*y;curve=np.sin(q+np.sin(x*2+t)+.6*np.cos(y*4-t))
            wv=np.abs(curve);a=np.exp(-wv*8)*(0.42+.2*np.sin(2*x-t))
            b=np.exp(-((x-.6*np.cos(t))**2+(y+.4*np.sin(t))**2)*.75)
            rgb=base+col*(.68*b)[...,None]+hi*(a*.58)[...,None]
        else:
            spiral=np.sin(ang*3+4*r+t)
            mist=np.exp(-r*r*.6)*(.25+.18*spiral)
            rgb=base+col*mist[...,None]+hi*(np.exp(-((y+.2*np.sin(2*x+t))**2)*8)*np.exp(-x*x*.7)*.12)[...,None]
        rgb=np.clip(rgb*vignette[...,None],0,255).astype(np.uint8)
        img=Image.fromarray(rgb)
        dr=ImageDraw.Draw(img,'RGBA')
        for sx,sy,sz,a in stars:
            p=(sx+1.7778)/3.5556*(W-1)+math.sin(t+a)*4
            q=(sy+1)*.5*(H-1)+math.cos(t+a)*3
            alpha=int(20+sz*70*(.6+.4*math.cos(t+a)))
            rr=.5+sz*.7
            dr.ellipse((p-rr,q-rr,p+rr,q+rr),fill=(int(hi[0]),int(hi[1]),int(hi[2]),alpha))
        return img
    print('render',key,flush=True)
    frame(.85).resize((480,270),Image.Resampling.LANCZOS).save(thumb,optimize=True)
    cmd=['ffmpeg','-hide_banner','-loglevel','error','-y','-f','rawvideo','-pix_fmt','rgb24','-s',f'{W}x{H}','-r',str(FPS),'-i','-','-an','-c:v','libx264','-preset','veryfast','-crf','20','-pix_fmt','yuv420p','-threads','2','-movflags','+faststart',str(file)]
    proc=subprocess.Popen(cmd,stdin=subprocess.PIPE)
    assert proc.stdin
    try:
        for j in range(FPS*SECONDS):proc.stdin.write(frame(j/(FPS*SECONDS)*2*math.pi).tobytes())
        proc.stdin.close()
        if proc.wait()!=0:raise RuntimeError('ffmpeg failed')
    except:
        proc.kill();proc.wait();raise
    print('done',key,file.stat().st_size,flush=True)
with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:list(pool.map(render,range(len(palette))))
