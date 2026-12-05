import re,html,os,sys
import schema as s
OUT=sys.argv[1]
def esc(x): return html.escape(x,quote=False)
def short(ty): return 'enum' if ty.startswith('enum') else ty
def keyflag(f):
    toks=f.split(',')
    k=[]
    if 'PK' in toks:k.append('PK')
    if any(t.startswith('FK=') for t in toks):k.append('FK')
    if 'UQ' in toks:k.append('UQ')
    return ' '.join(k)
def node(t,d,full=True):
    col=s.G[d['group']][1]
    tag=' ◆T' if d['scoped'] else ''
    rows=f'<TR><TD COLSPAN="3" BGCOLOR="{col}"><FONT COLOR="white"><B>{t}{tag}</B></FONT></TD></TR>'
    rows+=f'<TR><TD COLSPAN="3" BGCOLOR="#F2F2F2"><FONT POINT-SIZE="9">{esc(d["fa"])}</FONT></TD></TR>'
    if full:
        for n,ty,f in d['cols']:
            nul='' if 'NULL' in f.split(',') else ''
            rows+=(f'<TR><TD ALIGN="LEFT"><FONT POINT-SIZE="8" COLOR="#666666">{keyflag(f) or "&#160;"}</FONT></TD>'
                   f'<TD ALIGN="LEFT"><FONT POINT-SIZE="9">{n}</FONT></TD>'
                   f'<TD ALIGN="LEFT"><FONT POINT-SIZE="8" COLOR="#666666">{esc(short(ty))}{"?" if "NULL" in f.split(",") else ""}</FONT></TD></TR>')
    return f'  {t} [label=<<TABLE BORDER="0" CELLBORDER="1" CELLSPACING="0" CELLPADDING="3">{rows}</TABLE>>];\n'
def dot(full):
    o=['digraph ER{\n graph[rankdir=LR, fontname="DejaVu Sans", nodesep=0.35, ranksep=1.0, splines=true, pad=0.4, labelloc=t, fontsize=22,',
       ' label="InsuHub — Entity Relationship Model%s\\n◆T = tenant-scoped table (tenant_id → tenants)   |   PK primary key · FK foreign key · UQ unique · ? nullable   |   crow\'s foot = many, bar = one, circle = optional"];\n'%('' if full else ' (overview)'),
       ' node[shape=plain, fontname="DejaVu Sans"];\n edge[color="#7F7F7F", arrowsize=0.8, dir=both];\n']
    for g,(title,col) in s.G.items():
        o.append(f' subgraph cluster_{g}{{ label="{title}"; fontsize=14; style="rounded,dashed"; color="{col}"; fontcolor="{col}";\n')
        for t,d in s.T.items():
            if d['group']==g:o.append(node(t,d,full))
        o.append(' }\n')
    for c,col,p,nullable,uq in s.fks():
        if col=='tenant_id' and not (s.T[c]['group']=='platform' or c=='users'):continue
        head='tee' if uq else ('crowodot' if nullable else 'crow')
        tail='teeodot' if nullable and not uq else 'tee'
        o.append(f' {p} -> {c} [arrowtail={tail}, arrowhead={head}, tooltip="{c}.{col}"];\n')
    o.append('}\n');return ''.join(o)
os.makedirs(OUT,exist_ok=True)
open(f'{OUT}/er_full.dot','w').write(dot(True))
open(f'{OUT}/er_overview.dot','w').write(dot(False))
# Mermaid
m=['erDiagram']
for c,col,p,nullable,uq in s.fks():
    if col=='tenant_id':continue
    rel='||--o|' if uq else ('|o--o{' if nullable else '||--o{')
    m.append(f'  {p} {rel} {c} : "{col}"')
for t,d in s.T.items():
    m.append(f'  {t} {{')
    for n,ty,f in d['cols']:
        k=keyflag(f).replace(' ',', ')
        base=re.sub(r'\(.*\)','',ty)
        m.append(f'    {base} {n}'+(f' {k}' if k else ''))
    m.append('  }')
open(f'{OUT}/er_model.mmd','w').write('\n'.join(m)+'\n')
# DDL
d=['-- InsuHub — PostgreSQL schema (proposed, generated from the ER model)\n-- All tenant-scoped tables carry tenant_id; enforce Row-Level Security per FR-MT-002.\nCREATE EXTENSION IF NOT EXISTS "pgcrypto";\n']
def sqltype(ty):
    if ty.startswith('enum'):return 'varchar(40)'
    return ty
for t,dd in s.T.items():
    d.append(f'\nCREATE TABLE {t} (  -- {dd["fa"]}')
    lines=[];pks=[]
    for n,ty,f in dd['cols']:
        toks=f.split(',')
        line=f'  {n} {sqltype(ty)}'
        if 'PK' in toks:pks.append(n)
        if n=='id':line+=' DEFAULT gen_random_uuid()'
        if 'NULL' not in toks and 'PK' not in toks:line+=' NOT NULL'
        if 'UQ' in toks and not any(x.startswith('FK=') for x in toks) :line+=' UNIQUE'
        if ty.startswith('enum'):
            vals=ty[5:-1].split(',');line+=f" CHECK ({n} IN ({', '.join(repr(v) for v in vals)}))"
        lines.append(line)
    lines.append(f'  PRIMARY KEY ({", ".join(pks)})')
    d.append('\n'.join([l+',' if i<len(lines)-1 else l for i,l in enumerate(lines)])+'\n);')
d.append('\n-- Foreign keys')
for c,col,p,_,uq in s.fks():
    d.append(f'ALTER TABLE {c} ADD CONSTRAINT fk_{c}_{col} FOREIGN KEY ({col}) REFERENCES {p}(id);')
d.append('\n-- Composite / extra unique constraints and indexes')
d+= ['ALTER TABLE customers ADD CONSTRAINT uq_customers_tenant_nid UNIQUE (tenant_id, national_id);',
     'ALTER TABLE vehicles ADD CONSTRAINT uq_vehicles_tenant_plate UNIQUE (tenant_id, plate);',
     'ALTER TABLE policies ADD CONSTRAINT uq_policies_number UNIQUE (insurance_company_id, policy_number);',
     'ALTER TABLE users ADD CONSTRAINT uq_users_mobile UNIQUE (tenant_id, mobile);',
     'ALTER TABLE policies ADD CONSTRAINT uq_policies_order UNIQUE (order_id);',
     'CREATE UNIQUE INDEX uq_one_selected_quote ON quotes(inquiry_id) WHERE is_selected;']
for t,dd in s.T.items():
    if dd['scoped']:d.append(f'CREATE INDEX ix_{t}_tenant ON {t}(tenant_id);')
open(f'{OUT}/schema.sql','w').write('\n'.join(d)+'\n')
# Dictionary
md=['# InsuHub — Data Dictionary\n','تولیدشده از همان مدل ER. ستون `tenant_id` در جداولی که با ◆T مشخص شده‌اند اجباری و مبنای tenant isolation است.\n']
for g,(title,_) in s.G.items():
    md.append(f'\n## {title}\n')
    for t,dd in s.T.items():
        if dd['group']!=g:continue
        md.append(f'\n### `{t}`{" ◆T" if dd["scoped"] else ""} — {dd["fa"]}\n\n| Column | Type | Constraints |\n| --- | --- | --- |')
        for n,ty,f in dd['cols']:
            cons=[]
            for tok in f.split(','):
                if tok=='PK':cons.append('PK')
                elif tok=='UQ':cons.append('UNIQUE')
                elif tok=='NULL':cons.append('nullable')
                elif tok.startswith('FK='):cons.append(f'FK → {tok[3:]}.id')
            md.append(f'| `{n}` | `{ty}` | {", ".join(cons) or "NOT NULL"} |')
open(f'{OUT}/data_dictionary.md','w').write('\n'.join(md)+'\n')
