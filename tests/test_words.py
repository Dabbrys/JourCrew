from sansur.words import WordList, normalize


def test_normalize_turkish_case():
    assert normalize("IŞIK") == "ışık"
    assert normalize("İstanbul!") == "istanbul"


def test_exact_and_prefix():
    w = WordList(["# yorum", "", "elma", "armut*"])
    assert len(w) == 2
    assert w.matches("Elma")
    assert not w.matches("elmalar")
    assert w.matches("armutlar")
    assert w.matches("ARMUT")
    assert not w.matches("kiraz")


def test_grammar_expands_prefix_with_vocab():
    w = WordList(["elma", "armut*", "yok"])
    words, missing = w.grammar({"elma", "armut", "armutlar", "kiraz"})
    assert words == ["armut", "armutlar", "elma"]
    assert missing == ["yok"]


def test_grammar_without_vocab():
    words, missing = WordList(["elma", "armut*"]).grammar(None)
    assert words == ["armut", "elma"] and missing == []
