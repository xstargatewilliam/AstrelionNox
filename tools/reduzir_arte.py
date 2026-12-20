"""Reduz a arte original (art/originais) para os PNGs do mod (src/StarDragon.Plugin/assets).
Uso: python tools/reduzir_arte.py   (precisa de: pip install pillow numpy opencv-python)"""
import os, numpy as np, cv2
from PIL import Image, ImageEnhance
RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(RAIZ, 'art', 'originais')
OUT = os.path.join(RAIZ, 'src', 'StarDragon.Plugin', 'assets')
CONTORNO = np.array([10, 8, 28])

def carregar(nome):
    return np.array(Image.open(os.path.join(SRC, nome)).convert('RGBA')).astype(np.float32) / 255

def recortar_e_reduzir(a, tw, th, margem):
    m = a[..., 3] > 0.12
    ys, xs = np.where(m); a = a[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    h, w = a.shape[:2]; iw, ih = tw - 2 * margem, th - 2 * margem
    s = min(iw / w, ih / h); nw, nh = max(1, round(w * s)), max(1, round(h * s))
    pm = a.copy(); pm[..., :3] *= pm[..., 3:]
    r = cv2.resize(pm, (nw, nh), interpolation=cv2.INTER_AREA)
    c = np.zeros((th, tw, 4), np.float32); y0 = (th - nh) // 2; x0 = (tw - nw) // 2
    c[y0:y0 + nh, x0:x0 + nw] = r
    al = c[..., 3:]; c[..., :3] = np.where(al > 1e-4, c[..., :3] / np.maximum(al, 1e-4), 0)
    return c

def quantizar(rgb, mask, n):
    px = rgb[mask]
    if len(px) == 0: return rgb
    im = Image.fromarray(px.reshape(1, -1, 3)).quantize(n, method=Image.MEDIANCUT, dither=Image.Dither.NONE).convert('RGB')
    out = rgb.copy(); out[mask] = np.array(im).reshape(-1, 3); return out

def duro(c, n, contorno, limiar=0.5, limpar=True):
    mask = c[..., 3] >= limiar
    if limpar:  # tira pixels soltos
        k = cv2.filter2D(mask.astype(np.uint8), -1, np.ones((3, 3), np.uint8), borderType=cv2.BORDER_CONSTANT)
        mask &= k > 1
    rgb = (np.clip(c[..., :3], 0, 1) * 255).astype(np.uint8)
    rgb = quantizar(rgb, mask, n)
    a = np.zeros(mask.shape + (4,), np.uint8); a[mask, :3] = rgb[mask]; a[mask, 3] = 255
    if contorno:
        dil = cv2.dilate(mask.astype(np.uint8), np.array([[0, 1, 0], [1, 1, 1], [0, 1, 0]], np.uint8)) > 0
        borda = dil & ~mask; a[borda, :3] = CONTORNO; a[borda, 3] = 255
    return a

def suave(c, n, niveis_alfa, cinza=False):
    al = c[..., 3]
    rgb = (np.clip(c[..., :3], 0, 1) * 255).astype(np.uint8)
    if cinza:
        g = cv2.cvtColor(rgb, cv2.COLOR_RGB2GRAY); rgb = np.dstack([g, g, g])
    mask = al > 0.04
    rgb = quantizar(rgb, mask, n)
    aq = np.round(al * (niveis_alfa - 1)) / (niveis_alfa - 1)
    a = np.zeros(al.shape + (4,), np.uint8); a[..., :3] = rgb; a[..., 3] = (aq * 255).astype(np.uint8); a[~mask] = 0
    return a

def saturado(nome, w, h, margem, n):
    """Ícones e cometa: realça cor e contraste e usa a mediana de cada bloco 4x4 (sem 'lama'), com contorno."""
    c = recortar_e_reduzir(carregar(nome), w * 4, h * 4, margem * 4)
    rgb = (np.clip(c[..., :3], 0, 1) * 255).astype(np.uint8)
    pil = ImageEnhance.Contrast(ImageEnhance.Color(Image.fromarray(rgb)).enhance(1.35)).enhance(1.25)
    rgb = np.array(pil).astype(np.float32) / 255
    blur = cv2.GaussianBlur(rgb, (0, 0), 2.0); c[..., :3] = np.clip(rgb * 1.8 - blur * 0.8, 0, 1)
    pm = c.reshape(h, 4, w, 4, 4).transpose(0, 2, 1, 3, 4).reshape(h, w, 16, 4)
    al = pm[..., 3].mean(-1)
    col = np.nan_to_num(np.median(np.where(pm[..., 3:] > 0.3, pm[..., :3], np.nan), axis=2))
    return duro(np.dstack([col, al]).astype(np.float32), n, True)

def recolorir(estrela, paradas):
    s = estrela.astype(float); vis = s[..., 3] > 0
    lum = (0.3 * s[..., 0] + 0.59 * s[..., 1] + 0.11 * s[..., 2]) / 255
    lum = np.clip((lum - lum[vis].min()) / (np.ptp(lum[vis]) + 1e-6), 0, 1)
    o = s.copy()
    for ch in range(3): o[..., ch] = np.interp(lum, [p for p, _ in paradas], [c[ch] for _, c in paradas])
    o[~vis] = 0
    return o.astype(np.uint8)

def salvar(nome, a): Image.fromarray(a).save(os.path.join(OUT, nome))

if __name__ == '__main__':
    # ícones em 16x16: as telas do jogo desenham pelo tamanho em pixels (o Alho tem 13 px)
    salvar('dente_dragao_estelar.png', saturado('presa_cristalina_cosmica.png', 16, 16, 0, 20))
    salvar('olho_dragao_estelar.png', saturado('olho_cosmico.png', 16, 16, 0, 20))
    salvar('cometa.png', saturado('cometa_de_cristal.png', 32, 48, 1, 24))
    salvar('area_anel.png', duro(recortar_e_reduzir(carregar('anel_cosmico_azul.png'), 128, 128, 0), 20, False, 0.45, False))
    salvar('area_fundo.png', suave(recortar_e_reduzir(carregar('vortice_galactico.png'), 128, 128, 0), 12, 6, cinza=True))
    salvar('olho_moldura.png', duro(recortar_e_reduzir(carregar('moldura_dourada.png'), 128, 128, 0), 16, False))
    estrela = duro(recortar_e_reduzir(carregar('estrela_azul.png'), 16, 16, 0), 8, False, 0.45, False)
    salvar('estrela.png', estrela)
    salvar('estrela_dourada.png', recolorir(estrela, [(0, (40, 22, 6)), (0.35, (190, 110, 20)), (0.7, (255, 200, 60)), (1, (255, 250, 220))]))
    salvar('estrela_branca.png', recolorir(estrela, [(0, (30, 30, 40)), (0.35, (150, 150, 165)), (0.7, (225, 225, 235)), (1, (255, 255, 255))]))
    salvar('brilho.png', suave(recortar_e_reduzir(carregar('orbe_de_luz_azul.png'), 64, 64, 0), 10, 8))
    print('Arte reduzida em', OUT)
