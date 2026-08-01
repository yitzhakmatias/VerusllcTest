"""
Reference port of DomainSimilarityRelevanceStrategy, used to validate the
expected outcomes encoded in the NUnit test matrix before running dotnet test.

Not part of the build. Kept in the repo because the tuning of the weights and
the threshold is only defensible if the numbers behind it can be reproduced.

Run: python3 verify_relevance.py
"""
import re
import sys

LEGAL_SUFFIXES = {
    "inc", "incorporated", "llc", "llp", "lp", "ltd", "limited", "co", "corp",
    "corporation", "company", "gmbh", "ag", "sa", "sas", "srl", "bv", "nv",
    "plc", "pty", "oy", "ab", "as", "kk", "spa", "sl", "the", "group", "holdings",
}

GENERIC_TOKENS = {
    "systems", "solutions", "services", "technologies", "technology", "software",
    "consulting", "partners", "ventures", "labs", "digital", "global", "international",
    "enterprises", "industries", "media", "studio", "studios", "works", "agency",
}

MULTI_PART_SUFFIXES = {
    "co.uk", "org.uk", "ac.uk", "gov.uk", "me.uk", "net.uk",
    "com.au", "net.au", "org.au", "edu.au", "gov.au",
    "co.nz", "net.nz", "org.nz", "co.jp", "or.jp", "ne.jp", "ac.jp",
    "com.br", "net.br", "org.br", "co.za", "org.za",
    "com.mx", "com.ar", "com.co", "com.sg", "com.hk", "com.tr",
    "co.in", "net.in", "org.in", "co.kr", "com.cn", "net.cn", "org.cn",
}

W_DIRECT, W_COVERAGE, W_FUZZY, W_ACRONYM = 0.45, 0.30, 0.15, 0.20
MEAN_BLEND = 0.40
THRESHOLD = 0.55


def normalize_name(value):
    cleaned = re.sub(r"[^a-z0-9]+", " ", value.lower())
    tokens = [t for t in cleaned.split() if t not in LEGAL_SUFFIXES]
    if not tokens:
        tokens = cleaned.split()
    return " ".join(tokens)


def split_host(host):
    stripped = host[4:] if host.startswith("www.") else host
    parts = [p for p in stripped.split(".") if p]
    if len(parts) == 1:
        return parts[0], ""
    if len(parts) >= 3:
        last_two = f"{parts[-2]}.{parts[-1]}"
        if last_two in MULTI_PART_SUFFIXES:
            return parts[-3], last_two
    return parts[-2], parts[-1]


def domain_label(url):
    host = re.sub(r"^https?://", "", url.lower()).split("/")[0].split(":")[0]
    return split_host(host)[0]


def split_label(label):
    tokens, current, current_is_digit = [], "", False
    for c in label:
        if c in "-_":
            if current:
                tokens.append(current)
                current = ""
            continue
        is_digit = c.isdigit()
        if current and is_digit != current_is_digit:
            tokens.append(current)
            current = ""
        current_is_digit = is_digit
        current += c
    if current:
        tokens.append(current)
    return tokens


def compact(value):
    return "".join(c.lower() for c in value if c.isalnum())


def jaro(a, b):
    if a == b:
        return 1.0
    if not a or not b:
        return 0.0
    window = max(0, max(len(a), len(b)) // 2 - 1)
    a_matched = [False] * len(a)
    b_matched = [False] * len(b)
    matches = 0
    for i, ch in enumerate(a):
        start, end = max(0, i - window), min(i + window + 1, len(b))
        for j in range(start, end):
            if b_matched[j] or ch != b[j]:
                continue
            a_matched[i] = b_matched[j] = True
            matches += 1
            break
    if matches == 0:
        return 0.0
    transpositions, k = 0, 0
    for i, ch in enumerate(a):
        if not a_matched[i]:
            continue
        while not b_matched[k]:
            k += 1
        if ch != b[k]:
            transpositions += 1
        k += 1
    m = float(matches)
    return (m / len(a) + m / len(b) + (m - transpositions / 2.0) / m) / 3.0


def jaro_winkler(a, b, scale=0.1):
    j = jaro(a, b)
    if j <= 0.7:
        return j
    prefix, cap = 0, min(4, len(a), len(b))
    while prefix < cap and a[prefix] == b[prefix]:
        prefix += 1
    return j + prefix * scale * (1.0 - j)


def bigrams(value):
    result = {}
    for i in range(len(value) - 1):
        bg = value[i:i + 2]
        result[bg] = result.get(bg, 0) + 1
    return result


def dice(a, b):
    if len(a) < 2 or len(b) < 2:
        return 1.0 if a == b else 0.0
    ab, bb = bigrams(a), bigrams(b)
    intersection = sum(min(v, bb.get(k, 0)) for k, v in ab.items())
    return 2.0 * intersection / (len(a) - 1 + len(b) - 1)


def longest_common_substring(a, b):
    if not a or not b:
        return 0
    prev = [0] * (len(b) + 1)
    best = 0
    for i in range(1, len(a) + 1):
        cur = [0] * (len(b) + 1)
        for j in range(1, len(b) + 1):
            if a[i - 1] == b[j - 1]:
                cur[j] = prev[j - 1] + 1
                best = max(best, cur[j])
        prev = cur
    return best


def direct_match(name_c, domain_c):
    if not name_c or not domain_c:
        return 0.0
    if name_c == domain_c:
        return 1.0
    if name_c in domain_c:
        return 0.75 + 0.25 * (len(name_c) / len(domain_c))
    if domain_c in name_c:
        return 0.70 + 0.25 * (len(domain_c) / len(name_c))
    common = longest_common_substring(name_c, domain_c)
    shortest = min(len(name_c), len(domain_c))
    return (common / shortest) * 0.7 if common >= 3 else 0.0


def token_coverage(name_tokens, domain_c):
    if not name_tokens or not domain_c:
        return 0.0
    matched_w = total_w = 0.0
    for token in name_tokens:
        weight = 0.35 if token in GENERIC_TOKENS else min(len(token), 12)
        total_w += weight
        if len(token) >= 3 and token in domain_c:
            matched_w += weight
        elif len(token) >= 4 and jaro_winkler(token, domain_c) >= 0.88:
            matched_w += weight * 0.8
    return matched_w / total_w if total_w else 0.0


def fuzzy(name_c, domain_c):
    if not name_c or not domain_c:
        return 0.0
    return jaro_winkler(name_c, domain_c) * 0.6 + dice(name_c, domain_c) * 0.4


def acronym_signal(name_tokens, domain_c, domain_tokens):
    if len(name_tokens) < 2 or not domain_c:
        return 0.0
    acro = "".join(t[0] for t in name_tokens)
    if acro == domain_c:
        return 1.0
    domain_acro = "".join(t[0] for t in domain_tokens)
    if len(domain_tokens) >= 2 and acro == domain_acro:
        return 0.9
    if len(acro) >= 2 and acro in domain_c:
        return 0.65
    return 0.0


def assess(name, url):
    normalized = normalize_name(name)
    name_tokens = normalized.split()
    label = domain_label(url)
    name_c, domain_c = compact(normalized), compact(label)
    domain_tokens = split_label(label)

    scores = [
        ("direct-match", direct_match(name_c, domain_c), W_DIRECT),
        ("token-coverage", token_coverage(name_tokens, domain_c), W_COVERAGE),
        ("fuzzy-similarity", fuzzy(name_c, domain_c), W_FUZZY),
        ("acronym", acronym_signal(name_tokens, domain_c, domain_tokens), W_ACRONYM),
    ]
    total_w = sum(w for _, _, w in scores)
    weighted = sum(s * w for _, s, w in scores) / total_w if total_w else 0.0
    strongest = max(s for _, s, _ in scores)
    score = max(0.0, min(1.0, weighted * MEAN_BLEND + strongest * (1.0 - MEAN_BLEND)))
    return score, scores


SHOULD_ACCEPT = [
    ("Example", "https://www.example.com"),
    ("Contoso", "https://contoso.com"),
    ("Acme Widgets", "https://acmewidgets.com"),
    ("Acme Widgets", "https://acme-widgets.com"),
    ("Acme Widgets, Inc.", "https://acmewidgets.com"),
    ("Northwind Traders", "https://www.northwindtraders.com"),
    ("Northwind Traders", "https://northwind.com"),
    ("Adventure Works Cycles", "https://adventure-works.com"),
    ("Fabrikam Residences", "https://fabrikam.com"),
    ("Microsoft Corporation", "https://www.microsoft.com"),
    ("Contoso", "https://www.contoso.co.uk"),
    ("Contoso", "https://shop.contoso.com"),
    ("International Business Machines", "https://www.ibm.com"),
    ("Tailspin Toys", "https://www.tailspintoys.com"),
    ("General Electric", "https://www.ge.com"),
    ("Hewlett Packard Enterprise", "https://www.hpe.com"),
    ("Acme", "https://acmecorp.com"),
    ("Contoso Manufacturing", "https://www.contoso.com"),
    ("Tailspin Toys", "https://tailspin.com"),
    ("Wide World Importers", "https://wideworldimporters.com"),
    ("Blue Yonder Airlines", "https://blueyonder.com"),
    ("Woodgrove Bank", "https://woodgrove.com"),
    ("Proseware Inc", "https://proseware.co.uk"),
    ("Litware", "https://www.litware.com"),
    ("Acme Widgets", "https://acme-widgets.co.uk"),
]

SHOULD_REJECT = [
    ("Acme Widgets", "https://www.google.com"),
    ("Contoso", "https://facebook.com"),
    ("Northwind Traders", "https://example.com"),
    ("Tailspin Toys", "https://fabrikam.com"),
    ("My Company", "https://randomsite12345.com"),
    ("Anything At All", "http://localhost:4200"),
    ("Apple", "https://microsoft.com"),
    ("Bank of America", "https://chase.com"),
    ("Contoso Manufacturing", "https://tailspintoys.com"),
    ("Blue Yonder Airlines", "https://woodgrove.com"),
    ("Some Random Startup", "https://github.com"),
    ("Wide World Importers", "https://fabrikam.com"),
    ("Litware", "https://proseware.com"),
    ("Acme Widgets", "https://amazon.com"),
    ("Northwind", "https://southwind-industries.com"),
]


def main():
    failures = 0
    print(f"{'':4} {'score':>6}  {'dir':>5} {'cov':>5} {'fuz':>5} {'acr':>5}  name -> url")
    print("-" * 96)

    for label, cases, expect_relevant in (
        ("ACCEPT", SHOULD_ACCEPT, True),
        ("REJECT", SHOULD_REJECT, False),
    ):
        print(f"\n== expected to {label} ==")
        for name, url in cases:
            score, scores = assess(name, url)
            relevant = score >= THRESHOLD
            ok = relevant == expect_relevant
            if not ok:
                failures += 1
            mark = "PASS" if ok else "FAIL"
            s = {n: v for n, v, _ in scores}
            print(f"{mark:4} {score:6.3f}  "
                  f"{s['direct-match']:5.2f} {s['token-coverage']:5.2f} "
                  f"{s['fuzzy-similarity']:5.2f} {s['acronym']:5.2f}  "
                  f"{name!r} -> {url}")

    print("-" * 96)
    print(f"{failures} failure(s) out of {len(SHOULD_ACCEPT) + len(SHOULD_REJECT)} case(s); "
          f"threshold = {THRESHOLD}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
