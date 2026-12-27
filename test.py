from pathlib import Path
from struct import pack,pack_into
from compression import zstd
from hashlib import sha256
import tempfile, subprocess,sys
def pfs(files):
    names=table=data=b""
    for name,value in files.items():
        table+=pack("<QQII",len(data),len(value),len(names),0)
        data+=value
        names+=name.encode()+bytes(1)
    return b"PFS0"+pack("<III",len(files),len(names),0)+table+names+data
def nca(main=b"hello", data=b"world"):
    h=bytearray(16384)
    h[512:516]=b"NCA3"
    pack_into("<Q",h,520,17408)
    pack_into("<II",h,0x240,32,34)
    code=pfs({"main":main,"main.npdm":b"test"}).ljust(512,b"\0")
    hashes=sha256(code).digest()
    f=bytearray(512)
    pack_into("<HBBB",f,0,2,1,2,1)
    f[8:40]=sha256(hashes).digest()
    pack_into("<IIQQQQ",f,40,512,2,0,32,512,512)
    h[0x400:0x600]=f
    h[0x280:0x2a0]=sha256(f).digest()
    none=0xffffffff
    rom=bytearray(512)
    pack_into("<10Q",rom,0,80,80,4,84,24,108,4,112,40,160)
    pack_into("<I6II",rom,80,0,0,none,none,0,none,0,0)
    pack_into("<IIQQII8s",rom,112,0,none,0,5,none,8,b"data.bin")
    rom[160:165]=data
    section=bytes(rom)
    for i in range(5):
        section=sha256(section[:512]).digest()+bytes(480)+section
    f=bytearray(512)
    pack_into("<HBBB",f,0,2,0,3,1)
    pack_into("<4sIII",f,8,b"IVFC",0x20000,32,7)
    for i in range(6):
        pack_into("<QQII",f,24+24*i,512*i,512 if i==5 else 32,9,0)
    f[200:232]=sha256(section[:512]).digest()
    h[0x600:0x800]=f
    h[0x2a0:0x2c0]=sha256(f).digest()
    pack_into("<II",h,0x250,34,40)
    pack_into("<Q",h,520,20480)
    return bytes(h)+hashes.ljust(512,b"\0")+code+section
exe=Path(sys.argv[1]).resolve()
with tempfile.TemporaryDirectory() as tmp:
    root=Path(tmp)
    def run(name,*args,ok=True):
        r=subprocess.run([exe,name,*args],cwd=root)
        assert (r.returncode==0)==ok
    # CLI parsing and exit status should be independent of package contents.
    def check_cli(args, expected, message):
        result = subprocess.run([exe, *args], cwd=root, capture_output=True, text=True)
        assert result.returncode == expected, result
        assert message in result.stdout + result.stderr, result

    check_cli([], 2, "nxwrangler input")
    check_cli(["--help"], 0, "--update")
    check_cli(["a.nsp", "--keys"], 1, "Missing option value")
    check_cli(["a.nsp", "--raw", "--keep"], 1, "only one extraction mode")
    check_cli(["a.nsp", "--unpack", "-u", "b.nsz"], 1, "separate update")
    check_cli(["a.nsp", "--update", "a.nsp"], 1, "separate update")
    check_cli(["a.nsp", "-u", "b.nsz", "-u", "c.nsp"], 1, "only one update")

    raw=nca()
    ncz=raw[:16384]+b"NCZSECTN"+pack("<QQQQQ",1,16384,len(raw)-16384,1,0)+bytes(32)+zstd.compress(raw[16384:])
    (root/"a.nsz").write_bytes(pfs({"game.ncz":ncz,"info.txt":b"OK"}))
    (root/"b.nsp").write_bytes(pfs({"game.nca":raw}))
    (root/"bad.nsp").write_bytes(pfs({"../escape":b"no"}))
    (root/"prod.txt").write_text("header_key = "+"01"*32)
    run("bad.nsp","--raw",ok=False)
    run("a.nsz","--raw","-o","raw")
    assert (root/"raw/game.ncz").read_bytes()==ncz
    run("a.nsz","--unpack","-o","out")
    assert (root/"out/game.nca").read_bytes()==raw
    run("b.nsp","--unpack","-o","out",ok=False)
    for name in ["b.nsp","a.nsz"]:
        run(name)
        assert (root/(name[0]+"-extracted/game.program/exefs/main")).read_bytes()==b"hello"
        assert (root/(name[0]+"-extracted/game.program/romfs/data.bin")).read_bytes()==b"world"
    from cryptography.hazmat.primitives.ciphers import Cipher,algorithms,modes
    key=bytes(range(32))
    def encrypt_sector(i):
        cipher=Cipher(algorithms.AES(key),modes.XTS(i.to_bytes(16,"big"))).encryptor()
        return cipher.update(raw[i*512:(i+1)*512])+cipher.finalize()
    encrypted=b"".join(encrypt_sector(i) for i in range(6))+raw[3072:]
    (root/"encrypted.nsp").write_bytes(pfs({"game.nca":encrypted}))
    run("encrypted.nsp",ok=False)
    (root/"custom.txt").write_text("header_key = "+key.hex())
    run("encrypted.nsp","-k","custom.txt","--keep")
    assert (root/"encrypted-extracted/game.program/romfs/data.bin").read_bytes()==b"world"

    # A BKTR relocation table supplies the new hashes and suffix, while
    # the RomFS metadata and the first two file bytes come from the base.
    def delta(title=0x800,with_code=True):
        image=bytearray(nca(b"patch",b"woNEW"))
        start=34*512
        rom=image[start:]
        split=5*512+162
        rom[5*512:split]=bytes(162)
        tree=bytearray(32768)
        pack_into("<IIQQ",tree,0,0,1,len(rom),0)
        pack_into("<IIQ",tree,16384,0,3,len(rom))
        for i,(offset,source) in enumerate([(0,1),(2560,0),(split,1)]):
            pack_into("<QQI",tree,16400+20*i,offset,offset,source)
        pack_into("<QQ4sIII",image,0x700,len(rom),len(tree),b"BKTR",1,3,0)
        image[0x2a0:0x2c0]=sha256(image[0x600:0x800]).digest()
        pack_into("<II",image,0x250,34,104)
        pack_into("<QQ",image,520,104*512,title)
        if not with_code:
            image[0x240:0x250]=bytes(16)
        return bytes(image[:start]+rom+tree)
    patch=delta()
    packed=patch[:16384]+b"NCZSECTN"+pack("<QQQQQ",1,16384,len(patch)-16384,1,0)+bytes(32)+zstd.compress(patch[16384:])
    (root/"update.nsz").write_bytes(pfs({"game.ncz":packed}))
    (root/"update.nsp").write_bytes(pfs({"game.nca":patch}))
    for base in ("a.nsz","b.nsp"):
        for update in ("update.nsz","update.nsp"):
            dest=base+"-"+update
            run(base,"--update",update,"-o",dest,"--keep")
            program=root/dest/"game.program"
            assert (program/"exefs/main").read_bytes()==b"patch"
            assert (program/"romfs/data.bin").read_bytes()==b"woNEW"
            assert (root/dest/"update-package/game.nca").read_bytes()==patch
            assert (root/dest/"package/game.nca").read_bytes()==raw
    (root/"wrong.nsp").write_bytes(pfs({"update.nca":delta(0x1800)}))
    run("a.nsz","-u","wrong.nsp","-o","wrong",ok=False)
    assert not (root/"wrong").exists()
    (root/"data.nsp").write_bytes(pfs({"update.nca":delta(0,False)}))
    run("a.nsz","-u","data.nsp","-o","data")
    assert (root/"data/game.program/exefs/main").read_bytes()==b"hello"
    assert (root/"data/game.program/romfs/data.bin").read_bytes()==b"woNEW"
    assert not (root/"data/update-package").exists()
    print("All checks passed.")
