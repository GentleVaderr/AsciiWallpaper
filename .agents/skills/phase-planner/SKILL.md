---
name: phase-planner
description: Yeni bir geliştirme fazına başlarken işi küçük, derlenebilir ve test edilebilir adımlara bölmek için kullanılır. Doğrudan kod yazmaya geçmeden önce planlama aşamasında kullan.
---
# Faz Planlama Protokolü

1. **Bağlam Okuma:** `AGENTS.md` dosyasını ve mevcut proje klasör yapısını incele.
2. **Atomik Görevlere Bölme:** İstenen fazı en fazla 3 ila 6 küçük, bağımsız göreve böl. Her görev tek başına `dotnet build` ile derlenebilir olmalıdır.
3. **Kabul Kriterleri:** Her görev için "Bitti" (Done) kriterini netleştir (ör. "Sistem tepsisinde ikon görünür ve Çıkış'a basınca WorkerW temizlenir").
4. **Git Stratejisi:** Gerekirse yeni bir feature branch adı öner (ör. `feat/phase-1-workerw`).
5. **Onay Kapısı:** Planı kullanıcıya sun ve açık onay almadan hiçbir kod dosyası oluşturma veya düzenleme.