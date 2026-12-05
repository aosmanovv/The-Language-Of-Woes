import numpy as np, wave
sr=22050; bpm=66; beat=60/bpm; bars=8; L=int(sr*beat*4*bars)
out=np.zeros(L)
def hz(m): return 440*2**((m-69)/12)
def add(start,sig):
    i=int(start*sr)%L; idx=(np.arange(len(sig))+i)%L   # wraps: seamless loop
    np.add.at(out,idx,sig)
def pad(m,dur,amp):
    t=np.arange(int(sr*(dur+1.2)))/sr
    env=np.minimum(t/1.2,1)*np.clip((dur+1.2-t)/1.2,0,1)
    s=sum(np.sin(2*np.pi*hz(m)*d*t) for d in (0.997,1.0,1.004))/3
    s+=0.18*np.sin(2*np.pi*hz(m)*2*t)
    return amp*env*s*(0.85+0.15*np.sin(2*np.pi*0.21*t))
def bell(m,amp):
    t=np.arange(int(sr*2.5))/sr; f=hz(m)
    s=np.sin(2*np.pi*f*t)+0.35*np.sin(2*np.pi*f*2.76*t)*np.exp(-t*5)+0.2*np.sin(2*np.pi*f*2*t)
    return amp*s*np.exp(-t*2.2)*np.minimum(t/0.005,1)
# D minor: Dm - Bb - Gm - A, two bars each
chords=[(38,[50,57,62,65]),(34,[50,53,58,65]),(31,[50,55,58,62]),(33,[49,52,57,64])]
for k,(bass,notes) in enumerate(chords):
    s=k*8*beat
    add(s,pad(bass,8*beat,0.20))
    for n in notes: add(s,pad(n,8*beat,0.055))
mel=[(0,74),(1.5,77),(3,76),(4,69),(6.5,74),(8,70),(9.5,74),(11,77),(12.5,74),(16,67),(17.5,70),(19,74),(20,72),(22,70),(24,69),(25.5,73),(27,76),(28,79),(29.5,76),(31,73)]
for b,n in mel:
    add(b*beat,bell(n,0.11)); add((b+0.75)*beat,bell(n,0.028))
out/=np.abs(out).max()/0.7
with wave.open('music_loop.wav','wb') as w:
    w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes((out*32767).astype('<i2').tobytes())
print(L/sr, np.abs(np.diff(out)).max(), abs(out[0]-out[-1]))
