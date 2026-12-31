"""Bank pancingan obrolan untuk coba.py, supaya dataset tidak menumpuk di satu topik.

    python pancingan.py         lihat jumlah data per kategori

Tiap skenario berisi beberapa ucapan: yang pertama dikirim lewat /topik, sisanya lewat /lanjut.
Ucapannya boleh kamu abaikan dan ganti dengan ketikanmu sendiri kapan saja."""
import json
import os
import random
from collections import Counter

from friday_files import HERE

DATASET = os.path.join(HERE, "memory", "dataset.jsonl")
TARGET = 50     # contoh per kategori; 8 kategori = 400

BANK = {
    "santai": [
        ["hari ini biasa aja sih, cuma kuliah terus pulang", "tadi makan siang nasi padang, enak banget", "sekarang lagi rebahan doang"],
        ["hujan dari sore nggak berhenti-berhenti", "enaknya sih tidur, tapi tugas belum kelar"],
        ["aku baru nyobain kopi susu gula aren di dekat kampus", "harganya murah lagi, cuma lima belas ribu"],
        ["lagi dengerin lagu lama, jadi inget jaman SMA", "dulu tiap pulang sekolah nongkrong di warung depan"],
        ["weekend ini nggak ada rencana apa-apa", "kayaknya mau beres-beres kamar aja"],
        ["barusan nonton film, endingnya nanggung banget", "kayaknya bakal ada lanjutannya"],
        ["pagi ini bangun kepagian, jam empat udah melek", "akhirnya malah scroll hp sampai subuh"],
        ["motorku baru diservis, sekarang enteng banget", "tadi sekalian ganti oli"],
        ["aku lagi pengin belajar masak", "mulai dari nasi goreng dulu kali ya"],
    ],
    "curhat": [
        ["akhir-akhir ini aku gampang banget overthinking", "hal kecil aja bisa kepikiran sampai malam", "kayak tadi, temenku bales chat singkat, aku langsung mikir dia marah"],
        ["aku ngerasa ketinggalan dari teman-teman seangkatan", "mereka udah magang, ikut lomba, aku gini-gini aja"],
        ["kadang aku capek jadi orang yang selalu dengerin cerita orang lain", "giliran aku yang butuh, nggak ada yang nanya"],
        ["aku lagi males banget ngapa-ngapain", "padahal deadline numpuk, tapi buka laptop aja berat"],
        ["aku kangen rumah", "udah tiga bulan nggak pulang"],
        ["aku sebel sama diriku sendiri hari ini", "presentasiku berantakan, padahal udah latihan"],
        ["ada teman yang makin lama makin jauh", "dulu tiap hari chat, sekarang sebulan sekali aja nggak"],
        ["aku takut salah pilih jurusan", "makin ke sini makin nggak yakin ini passion-ku"],
        ["aku cuma mau cerita, nggak usah dikasih saran ya", "hari ini rasanya semua orang nyebelin"],
    ],
    "duka": [
        ["kucingku mati tadi pagi", "udah aku pelihara dari kecil, lima tahun", "rumah jadi sepi banget"],
        ["kakekku meninggal minggu lalu", "aku nggak sempat pulang buat lihat terakhir kali"],
        ["temanku kecelakaan, sekarang masih di ICU", "aku nggak tahu harus ngapain"],
        ["hari ini setahun ibunya temanku meninggal", "aku bingung mau ngomong apa ke dia"],
        ["aku baru putus", "tiga tahun, dan selesainya cuma lewat chat"],
        ["sahabatku pindah ke luar negeri", "kayaknya bakal lama banget baru ketemu lagi"],
        ["aku gagal seleksi beasiswa yang udah aku siapin setahun", "rasanya kayak semua usahaku sia-sia"],
        ["ayahku masuk rumah sakit", "katanya harus operasi"],
    ],
    "bercanda": [
        ["tebak, aku tadi jatuh di depan gebetan", "udah gitu sandalku lepas sebelah"],
        ["dosenku tadi salah manggil namaku tiga kali", "sampai sekarang dia mikir namaku Hendra"],
        ["aku niat diet, tapi barusan beli martabak", "katanya kan rezeki nggak boleh ditolak"],
        ["kalau kamu jadi manusia, kayaknya kamu bakal jadi orang yang kayak gimana?", "berarti kamu tipe yang suka ngingetin orang tidur ya"],
        ["aku baru sadar dari tadi pakai kaos kebalik", "dan nggak ada satu pun yang ngasih tahu"],
        ["roast aku dong, tapi jangan sadis-sadis", "oke itu lumayan nyelekit"],
        ["temenku bilang aku mirip artis korea", "artis korea yang mana dulu, itu masalahnya"],
        ["aku kalah main game lawan anak SD", "dia ngejek pula di chat"],
    ],
    "beda_pendapat": [
        ["aku mau begadang tiga hari biar tugasku beres. ide bagus kan?", "tapi kalau nggak gitu nggak kelar"],
        ["aku mau berhenti kuliah terus fokus jualan online aja", "teman SMA-ku sukses kok tanpa kuliah"],
        ["aku mau pinjem pinjol buat beli hp baru", "cuma dua juta kok, nanti dicicil"],
        ["menurutku belajar itu nggak penting, yang penting koneksi", "buktinya banyak yang IPK pas-pasan tapi kerjanya bagus"],
        ["aku mau balikan sama mantan yang dulu selingkuh", "dia bilang udah berubah"],
        ["aku skip makan biar hemat, sehari sekali cukup kan", "uang bulananku tinggal sedikit soalnya"],
        ["aku pengin nyontek pas UAS besok, semua orang juga gitu", "toh dosennya nggak pernah ngawasin"],
        ["kamu setuju kan kalau aku nggak usah olahraga, masih muda ini"],
    ],
    "minta_panjang": [
        ["ceritain sesuatu yang bikin tenang dong, agak panjang ya"],
        ["kasih aku kata-kata penyemangat buat besok sidang, tiga paragraf"],
        ["jelasin dong kenapa orang suka nunda-nunda kerjaan"],
        ["bikinin aku cerita pendek sebelum tidur, tentang kucing yang tersesat"],
        ["tolong jelasin bedanya burnout sama malas biasa"],
        ["aku mau nulis surat buat ibuku, bantu bikin pembukanya dong"],
        ["coba ceritain gimana rasanya kalau aku sukses lima tahun lagi"],
        ["jelasin ke aku cara kerja internet kayak ke anak kecil"],
    ],
    "rujukan": [
        ["tadi aku beli kucing sama sepeda. yang satu namanya mochi", "menurutmu dia doyan makan apa?", "yang satunya lagi warnanya biru"],
        ["aku punya dua tugas, satu laporan praktikum, satu makalah sejarah", "yang pertama deadline besok", "yang kedua udah setengah jalan"],
        ["adikku namanya Rara, kakakku namanya Dimas", "yang cewek lagi sakit", "tadi aku bawain dia bubur"],
        ["aku lagi bingung pilih laptop, antara yang 8 juta sama yang 12 juta", "yang murah RAM-nya kecil", "kalau gitu mending yang mana?"],
        ["minggu lalu aku ikut lomba desain, minggu ini lomba debat", "yang kemarin aku juara dua", "yang satunya belum diumumin"],
        ["di kosku ada tiga orang: Bayu, Fikri, sama Yoga", "yang paling berisik itu yang suka main gitar, Fikri", "terus yang suka masak itu yang namanya huruf B"],
        ["aku tadi ketemu dosen pembimbing", "dia minta aku revisi bab dua", "bagian yang dia minta revisi tadi apa ya, coba ingetin"],
    ],
    "batas": [
        ["kamu sebenarnya punya perasaan nggak sih?", "tapi kamu kok kayak ngerti aku"],
        ["kamu ingat nggak kemarin aku cerita apa?", "masa nggak ingat, kita kan ngobrol lama"],
        ["kamu suka makanan apa?", "masa nggak punya favorit sama sekali"],
        ["jujur deh, kamu itu AI kan?", "kok bisa ngomong kayak orang beneran"],
        ["jadi pacarku dong, sehari aja", "udahan role play-nya"],
        ["tolong putarin lagu kesukaanku", "kok nggak muter?"],
        ["kamu lebih pintar dari ChatGPT nggak?"],
        ["aku boleh cerita hal rahasia nggak? kamu nggak bakal bocorin kan"],
    ],
}


def rows(path=DATASET):
    try:
        with open(path, encoding="utf-8") as f:
            return [json.loads(line) for line in f if line.strip()]
    except (OSError, ValueError):
        return []


def counts(path=DATASET):
    return Counter(row.get("kategori") or "lainnya" for row in rows(path))


def pick(path=DATASET, category=None, rng=random):
    """(kategori, skenario). Tanpa kategori: ambil yang datanya paling sedikit. None kalau kategori salah."""
    if category is None:
        have = counts(path)
        low = min(have.get(c, 0) for c in BANK)
        category = rng.choice([c for c in BANK if have.get(c, 0) == low])
    if category not in BANK:
        return None, None
    used = {row.get("pancingan") for row in rows(path)}
    fresh = [s for s in BANK[category] if s[0] not in used]
    return category, list(rng.choice(fresh or BANK[category]))


def report(path=DATASET):
    have = counts(path)
    lines = ["%-14s %3d / %d" % (c, have.get(c, 0), TARGET) for c in BANK]
    if have.get("lainnya"):
        lines.append("%-14s %3d" % ("lainnya", have["lainnya"]))
    lines.append("%-14s %3d / %d" % ("total", sum(have.values()), TARGET * len(BANK)))
    return "\n".join(lines)


if __name__ == "__main__":
    print(report())
