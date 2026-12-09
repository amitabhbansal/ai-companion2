"""Build the illustrated architecture PDF from reviewed repository explanations.
Run: uv run --with reportlab --with pymupdf --with pillow python scripts/build_architecture_guide.py
"""
from pathlib import Path
import json, re, math
from html import escape
from reportlab.pdfgen import canvas
from reportlab.platypus import (BaseDocTemplate, PageTemplate, Frame, Paragraph, Spacer,
    PageBreak, CondPageBreak, KeepTogether, Table, TableStyle, Preformatted, Flowable)
from reportlab.platypus.tableofcontents import TableOfContents
from reportlab.lib import colors
from reportlab.lib.styles import ParagraphStyle
from reportlab.lib.enums import TA_LEFT
from reportlab.lib.pagesizes import A4
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'output/pdf/AI-Companion-2-Complete-Architecture-and-Memory-Guide.pdf'
OUT.parent.mkdir(parents=True, exist_ok=True)
FONT = Path('/System/Library/Fonts/Supplemental')
for name, filename in [('Body','Arial.ttf'),('Bold','Arial Bold.ttf'),('Italic','Arial Italic.ttf'),('Code','Courier New.ttf')]:
    pdfmetrics.registerFont(TTFont(name, str(FONT / filename)))
pdfmetrics.registerFontFamily('Body',normal='Body',bold='Bold',italic='Italic',boldItalic='Bold')
NAVY=colors.HexColor('#16304B'); TEAL=colors.HexColor('#097F85'); INK=colors.HexColor('#25394B')
MUTED=colors.HexColor('#526879'); PALE=colors.HexColor('#EAF5F4'); LIGHT=colors.HexColor('#F2F5F8')
AMBER=colors.HexColor('#FFF2D8'); W=A4[0]-92; H=A4[1]-102
styles={
 'body':ParagraphStyle('body',fontName='Body',fontSize=10,leading=14.2,textColor=INK,spaceAfter=8),
 'small':ParagraphStyle('small',fontName='Body',fontSize=8.8,leading=12.3,textColor=MUTED,spaceAfter=6),
 'h1':ParagraphStyle('h1',fontName='Bold',fontSize=22,leading=27,textColor=NAVY,spaceAfter=13),
 'h2':ParagraphStyle('h2',fontName='Bold',fontSize=13,leading=17,textColor=TEAL,spaceBefore=8,spaceAfter=7,keepWithNext=True),
 'q':ParagraphStyle('q',fontName='Bold',fontSize=10.5,leading=14,textColor=NAVY,spaceAfter=5),
 'follow':ParagraphStyle('follow',fontName='Body',fontSize=9.3,leading=12.8,textColor=MUTED,spaceAfter=8),
 'code':ParagraphStyle('code',fontName='Code',fontSize=8.1,leading=11,textColor=INK,backColor=LIGHT,borderPadding=9,spaceAfter=10),
 'cell':ParagraphStyle('cell',fontName='Body',fontSize=9,leading=12,textColor=INK),
 'th':ParagraphStyle('th',fontName='Bold',fontSize=9,leading=12,textColor=colors.white),
}

def clean(s):
    return s.replace('\u2011','-').replace('\u2013','-').replace('\u2014',' - ').replace('\u2019',"'").replace('\u2018',"'").replace('\u201c','"').replace('\u201d','"').replace('\u2026','...')
def p(s,kind='body'): return Paragraph(escape(clean(s)).replace('\n','<br/>'),styles[kind])
class Guide(BaseDocTemplate):
    def afterFlowable(self,flowable):
        if isinstance(flowable,Paragraph) and flowable.style.name=='h1':
            title=flowable.getPlainText(); key='chapter-'+re.sub(r'[^a-z0-9]+','-',title.lower()).strip('-')
            self.canv.bookmarkPage(key); self.canv.addOutlineEntry(title,key,0,False)
            self.notify('TOCEntry',(0,title,self.page,key))
def page(c,doc):
    c.saveState();c.setStrokeColor(TEAL);c.setLineWidth(1.2);c.line(46,A4[1]-35,A4[0]-46,A4[1]-35)
    c.setFillColor(MUTED);c.setFont('Body',7.3)
    c.drawString(46,A4[1]-27,'AI COMPANION 2  /  FROM FIRST PRINCIPLES TO TWO-LAYER MEMORY')
    c.line(46,37,A4[0]-46,37);c.drawString(46,24,'09 Dec 2026  |  Implemented behaviour + honest limits  |  No credentials')
    c.drawRightString(A4[0]-46,24,str(doc.page));c.restoreState()
class Diagram(Flowable):
    def __init__(self,height,nodes,edges): self.width=W;self.height=height;self.nodes=nodes;self.edges=edges
    def draw(self):
        c=self.canv
        for pts in self.edges:
            c.setStrokeColor(TEAL);c.setLineWidth(1.3);path=c.beginPath();path.moveTo(pts[0][0],self.height-pts[0][1])
            for x,y in pts[1:]:path.lineTo(x,self.height-y)
            c.drawPath(path)
            x0,y0=pts[-2];x,y=pts[-1];angle=math.atan2(y-y0,x-x0);size=6
            head=c.beginPath();head.moveTo(x,self.height-y)
            for off in (-.48,.48):head.lineTo(x-size*math.cos(angle+off),self.height-(y-size*math.sin(angle+off)))
            head.close();c.setFillColor(TEAL);c.drawPath(head,fill=1,stroke=0)
        for x,y,w,h,title,body,tone in self.nodes:
            c.setFillColor(PALE if tone=='teal' else LIGHT if tone=='light' else AMBER)
            c.setStrokeColor(TEAL if tone=='teal' else colors.HexColor('#CED8DF'));c.roundRect(x,self.height-y-h,w,h,8,fill=1,stroke=1)
            t=Paragraph(escape(title),ParagraphStyle('dt',fontName='Bold',fontSize=10,leading=12,textColor=NAVY));_,th=t.wrap(w-20,h);t.drawOn(c,x+10,self.height-y-10-th)
            b=Paragraph(escape(clean(body)),ParagraphStyle('db',fontName='Body',fontSize=9,leading=12,textColor=INK));_,bh=b.wrap(w-20,h-24)
            if th+bh+24>h:raise ValueError('Diagram text exceeds box: '+title)
            b.drawOn(c,x+10,self.height-y-16-th-bh)

story=[]
def chapter(title,hinglish=None,newpage=True):
    if story:
        if newpage: story.append(PageBreak())
        else: story.extend([CondPageBreak(235),Spacer(1,12)])
    story.append(p(title,'h1'))
    if hinglish:box('Hinglish anchor',hinglish)
def para(s):story.append(p(s))
def sub(s):story.append(p(s,'h2'))
def code(s):story.append(Preformatted(clean(s),styles['code']))
def box(title,s,warning=False):
    t=Table([[p(title,'q')],[p(s,'small')]],colWidths=[W]);t.setStyle(TableStyle([('BACKGROUND',(0,0),(-1,-1),AMBER if warning else PALE),('BOX',(0,0),(-1,-1),.4,colors.HexColor('#C9DDDD')),('LEFTPADDING',(0,0),(-1,-1),12),('RIGHTPADDING',(0,0),(-1,-1),12),('TOPPADDING',(0,0),(-1,0),10),('BOTTOMPADDING',(0,-1),(-1,-1),9)]));story.extend([t,Spacer(1,10)])
def table(headers,rows,widths=None):
    widths=widths or [W/len(headers)]*len(headers)
    data=[[p(x,'th') for x in headers]]+[[p(str(x),'cell') for x in row] for row in rows]
    t=Table(data,colWidths=widths,repeatRows=1,hAlign='LEFT');t.setStyle(TableStyle([('BACKGROUND',(0,0),(-1,0),NAVY),('ROWBACKGROUNDS',(0,1),(-1,-1),[LIGHT,colors.white]),('VALIGN',(0,0),(-1,-1),'TOP'),('LEFTPADDING',(0,0),(-1,-1),9),('RIGHTPADDING',(0,0),(-1,-1),9),('TOPPADDING',(0,0),(-1,-1),8),('BOTTOMPADDING',(0,0),(-1,-1),8),('LINEBELOW',(0,0),(-1,0),.5,TEAL)]));story.extend([t,Spacer(1,10)])
def ladder(items):
    h=len(items)*88-16
    nodes=[(30,i*88,W-60,72,t,b,'teal' if i%2==0 else 'light') for i,(t,b) in enumerate(items)]
    edges=[[(W/2,i*88+72),(W/2,(i+1)*88)] for i in range(len(items)-1)]
    story.extend([Diagram(h,nodes,edges),Spacer(1,12)])

# --- Beginner's illustrated book ---
story.append(Spacer(1,44));story.append(p('AI Companion 2','h1'))
story.append(Paragraph('The complete<br/>architecture &amp;<br/>memory guide',ParagraphStyle('cover',fontName='Bold',fontSize=36,leading=42,textColor=NAVY,spaceAfter=24)))
para('Learn the whole application from zero: chat, SQL, vectors, background workers, two memory scopes, corrections, deletion and failure handling.')
box('Made for understanding','Plain English explanations, Roman Hinglish anchors, worked data examples and labelled diagrams. The updated interview bank includes 128 main questions plus 128 follow-ups with answers.')
table(['Verified milestone','Result'],[['Backend regression tests','80 passed; 0 failed; 0 skipped. 18 cases use SQL Server.'],['Frontend','Production build and ESLint passed.'],['Real dependency demo','Extraction, updates, separate topics, cross-chat profile isolation, long recall, edits and Forget.'],['Existing demo','Retained: 40 messages and 40 raw vectors.']],[155,W-155])
para('This edition replaces the earlier guide for the current architecture. The older raw-message design is explained as a compatibility path, not confused with the new extracted-memory path.')
para('Prepared for Amitabh Bansal - 09 December 2026. No passwords, tokens or connection strings are included.')

chapter('How to read this book')
para('You do not need to know this repository first. Read the notebook analogy, follow one message through the system, and then look at the example tables. Only after that read the worker and interview sections.')
table(['If you have...','Read...'],[['20 minutes','The analogy, component map, old-versus-new table, two-scope example and final revision sheet.'],['One hour','All illustrated chapters, especially source evidence, updates, retrieval and failures.'],['Interview preparation time','Read each question, answer aloud, then attempt its follow-up without looking.']],[105,W-105])
sub('Three labels used throughout')
para('Implemented means the current code does it. Verified means a named test or live check exercised that boundary. Future means it is a possible next step and must not be presented as completed.')
box('One important correction','BackgroundService is a base class, not an interface. IServiceScopeFactory creates a DI scope. LockedBy is a worker-attempt token, not a user ID. Vectors are numerical search representations, not readable summaries.')
sub('What this guide does not claim')
para('The project is not a production-readiness certification. There is no load SLA, complete security audit, guaranteed factual extraction, full prompt token budget or exhaustive process-kill test. The new modal passed build/lint and its APIs were tested live; final visual browser verification was unavailable.')

chapter('Contents')
toc=TableOfContents();toc.levelStyles=[ParagraphStyle('toc',fontName='Body',fontSize=8.6,leading=10.5,textColor=INK,leftIndent=0,firstLineIndent=0,spaceBefore=0,spaceAfter=0)];story.append(toc)

chapter('01 / Start with a notebook','Chat history ek notebook hai. Recent context khula hua page hai. Memories labelled sticky notes hain. Companion profile ek chhota preference card hai.')
para('Imagine a tutor who has an official notebook for every lesson. The tutor cannot reread all notebooks for every question. Instead, they read the last page and retrieve a few useful notes. They also keep a small card saying how this particular student likes to learn.')
ladder([('Notebook: full transcript','SQL stores what the user and assistant actually said. The history screen can open the full notebook.'),('Open page: recent window','The model gets the latest 19 previous non-system messages, then the current user turn once.'),('Sticky notes: conversation memory','Separate current facts for separate topics, such as two different interviews. They belong only to this notebook.'),('Preference card: companion profile','A few stable user preferences/background facts can follow the user into a new chat with this same companion.')])
para('Qdrant is the similarity finder that helps locate relevant sticky notes. The worker is the helper reading a durable to-do list later. Ollama is the model server used to write replies, propose notes and generate embeddings.')

chapter('02 / The component map','SQL official record rakhta hai. Qdrant relevant IDs dhoondhta hai. LLM reply aur memory proposals banata hai.')
nodes=[(0,0,150,86,'React + TypeScript','Login, companions, chats, streaming and memory controls.','light'),(177,0,150,86,'ASP.NET Core API','Identity, ownership, validation and services.','teal'),(354,0,W-354,86,'Ollama','Chat/extraction model and embedding model.','light'),(0,122,230,100,'SQL Server','Users, companions, messages, memories, revisions, sources and durable jobs.','teal'),(270,122,W-270,100,'Qdrant','Derived vectors and scope/version metadata. Text remains in SQL.','teal'),(0,260,230,92,'Hosted workers','Raw index/cleanup worker and managed extraction/projection worker.','light'),(270,260,W-270,92,'OpenTelemetry / Aspire','Traces, logs and counters/gauges for operational observation.','light')]
story.append(Diagram(364,nodes,[[(150,43),(177,43)],[(327,43),(354,43)],[(228,86),(228,122)],[(252,86),(252,172),(270,172)],[(115,222),(115,260)],[(230,306),(270,306)]]));story.append(Spacer(1,12))
para('Controllers read the authenticated identity and map HTTP results. Services perform application work. EF Core translates LINQ into SQL and tracks writes. The API hosts both workers: this is one application process, not a fleet of separately deployed microservices.')
box('Why two databases?','SQL is good at ownership, relationships and transactions. Qdrant is good at vector similarity. A database with suitable vector support could combine these roles; two stores are a learning/design choice with consistency costs.')

chapter('03 / What existed, what changed','Pehle exact old messages embed hote the. Ab unke saath grounded topic notes aur narrow companion profile bhi bante hain.')
table(['Concern','Earlier design','Current design'],[['Stored search text','Original user/complete assistant message.','Original raw index retained; new extracted topic notes also have vectors.'],['Memory scope','Current conversation only.','Conversation topics plus a narrow user-and-companion profile.'],['Update a fact','Old and new source turns coexist; model interprets.','Update one topic root, add a revision, advance its version.'],['Evidence/control','Source transcript IDs; delete chat/companion.','Revision source links, direct memory edit/Forget, profile-use control.'],['Read path','Recent19 + older raw recall + current.','Recent19 + reference block + current; raw fallback if no active conversation notes.'],['Unchanged','Identity, companion persona and full history view.','Same persona construction; current once; normal/SSE share preparation.']],[86,(W-86)/2,(W-86)/2])
para('This is an additive migration. Existing chats are not automatically reprocessed and the retained demo is not reset. Old messages and migrated conversations default to no profile promotion/use; new chats default to profile enabled.')
box('Intentional compatibility cost','The raw indexing worker still runs and stores new raw vectors. This adds background compute. Removing it is a later decision after extraction coverage and migration/fallback policy are evaluated.',True)

chapter('04 / A single chat request, end to end','Request ka kaam aur background ka kaam alag commits mein hota hai. User ko har memory job complete hone ka wait nahi karwate.')
ladder([('1. Authenticate and scope','Resolve user ID; load only their companion/conversation. Validate message length and request shape.'),('2. Commit the source and work','Save user message, raw indexing job and managed extraction job in one SQL SaveChanges. Record profile consent on the turn.'),('3. Build model input','Fetch recent19 in SQL. Add enabled profile/current conversation notes, or eligible raw fallback. Add persona/current once.'),('4. Generate and save reply','Normal route returns JSON; streaming route sends SSE. Complete assistant reply gets a raw index job.'),('5. Background catches up','Workers process durable jobs, extract notes, version SQL state, embed current projections and maintain Qdrant.')])
para('If generation fails after step 2, the submitted user turn still exists. If indexing fails, the durable job remains. A successful reply does not mean background memory is already ready for a brand-new chat.')

chapter('05 / Twenty turns versus the full input','19 purane + 1 current = recent transcript budget 20. Persona aur memory reference uske alag hain.')
code('WHERE ConversationId = currentConversation\n  AND Role != "system" AND Id != currentMessageId\nORDER BY CreatedAt DESC, Id DESC\nTAKE 19\n\nToListAsync() -> Reverse() -> append current once')
table(['Path','Default model-input parts','Maximum count'],[['Managed notes','1 persona + optional 1 reference block + 19 previous + 1 current','22 messages'],['Raw fallback + profile','1 persona + optional profile block + up to 3 older raw + 19 previous + 1 current','25 messages'],['No memory/recent only','1 persona + 19 previous + 1 current','21 messages']],[100,W-175,75])
para('The reference block can hold up to three conversation notes and five profile categories. Those are data entries inside one message, not eight extra transcript turns. Their text may overlap recent meaning; the transcript current turn is still included exactly once.')
sub('Why Reverse instead of another sort?')
para('SQL selected the correct newest rows using CreatedAt and Id. Reversing preserves that SQL tie order. Sorting GUIDs again in .NET can disagree with SQL Server uniqueidentifier order. Real SQL tests use the special GUID pair to catch that mistake.')
box('A count is not a token budget','A long assistant reply can still be expensive. The extraction input has its own 20-message/16000-character bounds; the main chat prompt still needs an overall token/size policy.',True)

chapter('06 / Two scopes, without unwanted recall','Nayi chat mein companion user ko pehchane, lekin pehli chat ka poora interview/project recap na shuru kar de.')
table(['Stored item','Scope/key','May appear in a new chat?'],[['Acme interview is Friday.','conversation / acme_interview','No, only in its source conversation.'],['Beta interview is Thursday.','conversation / beta_interview','No, independent event note in that conversation.'],['User prefers Hinglish.','companion / language','Yes, same user + same companion, if profile enabled.'],['User is a C# developer.','companion / professional_background','Yes, same restricted boundary.']],[180,160,W-340])
sub('The five allowed profile categories')
para('preferred_name; language; communication_style; professional_background; learning_preference. The key must equal the category, so there is at most one current root per category for that companion. Compatible preferences should merge; a correction should replace only the corrected part.')
para('Dates, temporary goals, projects and other people\'s details are instructed to remain conversation scoped. The server enforces category/key/ownership/consent rules. It cannot fully prove that the model has correctly classified the meaning of a sentence.')
box('Isolation example','User U1 with companion C1 can share C1\'s profile between chats A and B. C2 has a different profile. User U2 cannot read U1\'s profile or notes. There is no user-wide/global memory search.')

chapter('07 / Follow the data through four turns','Ek badi summary baar-baar overwrite nahi hoti. Har independent topic ka apna root aur version hota hai.')
table(['Turn','User text','Accepted memory effect'],[['m01','My Acme interview is Monday.','Create A: acme_interview, v1, Monday.'],['m02','I prefer Hinglish.','Create P: companion language, v1.'],['m03','My Beta interview is Thursday.','Create B: beta_interview, v1. A unchanged.'],['m04','The Acme interview moved to Friday.','Update A to v2 Friday. B and P unchanged.'],['m05','Thanks!','No useful fact: operations = [].']],[47,219,W-266])
sub('After the worker finishes')
table(['Memory ID','Current projection','Scope','Version'],[['A','Acme interview is Friday.','chat A','2'],['B','Beta interview is Thursday.','chat A','1'],['P','User prefers Hinglish.','companion C1','1']],[70,236,123,W-429])
para('Memory A keeps the same ID when its text changes. Revision A/v1 preserves Monday until source deletion invalidates/scrubs it. A/v2 is the current fact. Qdrant eventually replaces point A with an embedding of the Friday text and payload version 2.')
box('What if two topics are similar?','The extractor sees existing candidate notes and must use their real IDs for updates. Different companies should get different topic keys. The server prevents arbitrary ID/category/key changes; semantic topic matching can still be wrong and needs quality tests.')

chapter('08 / The SQL tables, drawn','Current memory alag row hai. Uski old versions aur source links alag tables hain. Vector job ek durable to-do item hai.')
nodes=[(0,0,220,100,'ConversationMessages','Message ID, chat ID, role, text, CreatedAt, AllowCompanionMemory.','light'),(278,0,W-278,100,'ManagedMemories','Memory ID, owner/companion, scope/key, current text, Version, flags.','teal'),(0,144,220,110,'ManagedMemoryJobs','extract: source message ID. index: memory ID + target version. Lease, attempts, schedule and completion.','light'),(278,144,W-278,110,'MemoryRevisions','Memory ID + Version, text, valid/manual flag, source stamp.','light'),(278,296,W-278,88,'MemorySources','Revision ID -> message ID + conversation ID.','teal')]
story.append(Diagram(397,nodes,[[(110,100),(110,144)],[(389,100),(389,144)],[(389,254),(389,296)],[(278,340),(245,340),(245,50),(220,50)]]));story.append(Spacer(1,10))
para('A companion also has MemoryStateVersion for optimistic coordination. A conversation stores UseCompanionMemory. The source-message consent flag prevents later jobs from silently promoting an opted-out turn.')
para('Memory roots/jobs deliberately have no cascading companion FK, and source links do not FK to deleted messages. This lets tombstones and cleanup survive source deletion. Revision-to-memory and source-to-revision relationships do have cascades.')

chapter('09 / What a vector point looks like','Vector sirf numbers hain. Human-readable memory SQL mein hai. Qdrant payload filtering aur version check ke liye hai.')
code('SQL ManagedMemories (simplified)\nId: A\nScope: conversation\nScopeId: chat-A\nKey: acme_interview\nText: Acme interview is Friday.\nVersion: 2\nIsDeleted: false\n\nQdrant point (illustrative numbers/aliases)\n{\n  "id": "same-memory-guid-A",\n  "vector": [0.12, -0.04, 0.31, ... 768 numbers],\n  "payload": {\n    "userId": "U1", "companionId": "C1",\n    "scope": "conversation", "scopeId": "chat-A",\n    "category": "event", "version": 2,\n    "model": "embeddinggemma"\n  }\n}')
para('Aliases A/U1/C1 make the diagram readable; actual IDs are GUIDs and the user ID is an Identity string. No memory text is copied into the production payload. The collection companion_managed_memories_v1 uses 768-dimensional Cosine by default.')
box('Version fence','If SQL says A/v2 but Qdrant still returns A/v1, skip that candidate. Never let a stale vector alone choose a current or deleted fact. A later projection job upserts the same ID with current text/version.')

chapter('10 / How the extractor decides','LLM proposal deta hai. Server permission, exact quotes aur shape validate karta hai. LLM ko direct DB authority nahi dete.')
ladder([('Read bounded context','At most 20 turns up to the trigger; drop older whole turns to fit 16000 source characters. Existing candidate notes help resolve topics.'),('Ask for a structured plan','At most 6 create/update operations, or an empty list. One factual note per topic; no missing-information guesses.'),('Validate before applying','Check action, scope, key/category, text size, real update ID, source consent, trigger inclusion and exact user quotes.'),('Apply with a state gate','In SQL, compare companion MemoryStateVersion, then atomically write notes/revisions/sources/jobs and acknowledge the extraction attempt.')])
para('Assistant replies can clarify context, but cannot be evidence of user facts. A suggested plan is not automatically a user preference. A vague question or "Thanks" should yield no operations.')
box('Real limitation found in testing','The live model once proposed "name not specified". That was removed through Forget. The prompt now says not to fill missing categories, and validation rejects such placeholders. This catches that error class, not every possible hallucination.',True)

chapter('11 / Read an actual proposed operation','Quote ka source asli user turn hona chahiye. Quote exact hona useful hai, lekin interpretation correct hone ka proof nahi hai.')
code('{\n  "operations": [\n    {\n      "action": "update",\n      "scope": "conversation",\n      "category": "event",\n      "key": "acme_interview",\n      "text": "Acme interview is Friday.",\n      "memoryId": "existing-memory-guid-A",\n      "evidence": [\n        {\n          "messageId": "actual-user-turn-guid-m04",\n          "quote": "The Acme interview moved to Friday."\n        }\n      ]\n    }\n  ]\n}')
para('This JSON uses readable aliases. In real output the IDs must be supplied UUIDs from the input. If a short reply like "It moved to Friday" requires an earlier message to identify Acme, the plan must also cite the necessary earlier user message. The new trigger must always be cited.')
sub('Examples the server rejects')
para('An unknown update ID; profile category "interview"; evidence from an assistant; an invented quote; profile evidence from an opted-out turn; duplicate operations for the same topic; missing-information placeholder text; malformed or oversized output.')
para('Valid exact evidence does not prove a truthful conclusion. Semantic accuracy, sensitive implications and false profile promotion still require evaluation and direct user correction controls.')

chapter('12 / Updates, races and old jobs','LLM ko call karte waqt SQL transaction open nahi rakhte. Apply karte waqt snapshot stale ho gaya toh retry karte hain.')
ladder([('Snapshot','Read current companion state version, bounded source context and candidate memories.'),('LLM runs outside the transaction','Meanwhile another chat, manual edit or source deletion might change memory state.'),('Optimistic SQL gate','UPDATE companion only WHERE MemoryStateVersion matches snapshot. Zero rows means stale plan: rollback/retry.'),('Root ordering and commit','Skip a strictly older source turn; advance current root version, insert revision/evidence and projection job, acknowledge in the same transaction.')])
para('A slow old extraction must not turn Friday back into Monday. LastSourceAt plus SQL-GUID tie order protects source order at each root. A manual edit records a new source stamp and a distinct manual revision.')
box('Not a perfect merge engine','The state gate protects consistency of an apply, not language understanding. Two corrections can force a retry, and the new plan can still merge preferences poorly. Existing-topic matching and multilingual interpretation need a larger quality set.',True)

chapter('13 / Retrieval: from question to answer','Query ka vector abhi banta hai. Stored note ka vector background mein banta hai. Dono text same hone ki zaroorat nahi.')
ladder([('1. Read enabled profile','SQL returns up to 5 current allowed profile categories for this owner and companion.'),('2. Find conversation notes','Embed query; search managed Qdrant with user + companion + conversation scope + model filters. Default 12 candidates.'),('3. Recheck in SQL','Require active/not suppressed, same owner/companion/current conversation and matching vector/SQL version. Apply score threshold; keep up to 3.'),('4. Build one reference block','Attach profile and notes as untrusted background data after persona. Then chronological recent transcript and current turn once.')])
para('Default managed score threshold is 0.4, not a confidence percentage. Profile rows come straight from SQL because they are small and bounded; their stored vectors are not searched across conversations.')
para('If managed semantic recall fails, recent history and enabled profile still work. If the conversation already has active structured notes, raw fallback stays off to avoid obsolete source wording. If it has no notes, the original older-message fallback remains available.')

chapter('14 / Make the background work understandable','BackgroundService ka loop ek durable to-do list process karta hai. IServiceScopeFactory se har cycle ka fresh scoped DbContext milta hai.')
code('// Teaching sketch, not a copy of every production detail\npublic class Worker(IServiceScopeFactory scopes)\n    : BackgroundService\n{\n    protected override async Task ExecuteAsync(\n        CancellationToken stoppingToken)\n    {\n        while (!stoppingToken.IsCancellationRequested)\n        {\n            await using var scope = scopes.CreateAsyncScope();\n            var db = scope.ServiceProvider\n                .GetRequiredService<CompanionDbContext>();\n            // Find due work -> claim -> process -> ack/retry\n            await Task.Delay(1000, stoppingToken);\n        }\n    }\n}\n// Program.cs: services.AddHostedService<Worker>();')
table(['Piece','Why it exists'],[['BackgroundService / ExecuteAsync','Base class and long-lived async loop. Host starts it; cancellation stops it.'],['IServiceScopeFactory','The worker is host-lived; DbContext is scoped and not thread-safe. Create/dispose a scope.'],['ILogger / IConfiguration','Safe status/error logs and settings without embedding secrets/private prompts.'],['CancellationToken / async delay','Allow I/O and idle waits to stop promptly; avoid blocking a thread.']],[160,W-160])
para('StartAsync is part of the host lifecycle; overriding ExecuteAsync supplies the main loop here. This is not a special queue framework and does not create a separate worker deployment.')

chapter('15 / Durable jobs and reservations','Job SQL mein save hai, isliye restart par kaam bhoolte nahi. LockedBy attempt token hai; user ka ID nahi.')
table(['Field','Meaning'],[['SourceMessageId / MemoryId','Extract this user source, or project this memory root.'],['Attempts / NextAttemptAt','How many claims were consumed; when a retry is due.'],['LockedBy / LockedUntil','Current attempt token and recoverable reservation expiry.'],['CompletedAt / FailedAt','Success or terminal extraction state.'],['TargetVersion / LastError','Queued revision hint; safe exception type/status, not private content.']],[173,W-173])
code('Claim only if:\n  unfinished AND due AND no active reservation\n  AND Attempts == selectedAttempts\n  AND (projection OR Attempts < extractionCap)\n\nAtomically set:\n  LockedBy = new attempt token\n  LockedUntil = now + reservation\n  Attempts = Attempts + 1\n\nAck/fail only if:\n  same job + same token + unexpired + unfinished')
para('The affected-row count decides whether this attempt owns work. Selecting a candidate does not grant ownership. Due jobs drain sequentially; idle, lost-claim and cycle-error paths wait before polling again.')

chapter('16 / Failure cases you must be able to explain','SQL aur Qdrant ka ek distributed transaction nahi hai. Durable jobs aur idempotent effects se eventual consistency milti hai.')
table(['Failure point','What happens'],[['SQL source save fails','Message and its queued work roll back together. No committed source job.'],['LLM extraction fails/invalid plan','Owning attempt schedules retry; at the cap it becomes terminal. Source transcript remains.'],['SQL memory apply fails','Notes/revisions/projection jobs and extraction acknowledgement roll back together.'],['Qdrant write fails','Projection job stays retryable with capped backoff; SQL current memory remains.'],['Qdrant succeeds, ack fails','Retry writes the same stable ID using current SQL state; not a second point.'],['Process stops after claim','Reservation expires. Reclaim below cap; retire exhausted extraction after expiry.'],['Old owner wakes up','Guarded SQL update rejects stale token/expiry; current-state/order design protects projections.']],[160,W-160])
sub('Managed defaults')
para('Extraction cap 5 claims; processing timeout 120 seconds; reservation 180 seconds; idle poll 3 seconds. Retry begins at 10 seconds and doubles, capped at 300. Projection/deletion retries indefinitely. Host shutdown is distinguished from an attempt timeout.')
box('Trade-off, not magic','Projection processing holds SQL read locks through embedding/Qdrant write and acknowledgement to order concurrent edits/deletion. This can delay requests and create deadlock/timeout risks. No production load or complete fault campaign has validated those costs.',True)

chapter('17 / User controls and deletion','Forget saved note ko hatata hai. Source chat delete karna alag operation hai. Dono ko ek jaisa mat samjho.')
table(['Action','SQL effect','Vector effect'],[['Profile toggle off','Next turn uses no profile and records no profile-promotion consent. Other memory/transcript persists.','No mass deletion; old stored profile retained.'],['Edit memory','Require current Version; add manual revision; advance root; enqueue projection.','Eventually replace same point with new text/version.'],['Forget memory','Blank current/revision text; suppress exact topic key; queue projection deletion.','Eventually delete point; raw transcript vectors remain.'],['Delete source chat','Remove transcript; invalidate/scrub dependent revisions; roll back/hide affected profile; delete chat notes.','Durable raw cleanup + managed updates/deletes.'],['Delete companion','Delete its chats; tombstone all its managed memories; retain durable cleanup.','Remove scoped raw points and managed root points.']],[100,240,W-340])
para('The UI includes a Memories panel, Refresh, source-chat links, Edit and Forget. PUT/DELETE include the observed version; a stale edit receives 409 and must refresh. Edits are explicit user assertions, so they can survive the deletion of an earlier source chat.')
box('Forgetting is bounded','Suppression blocks one exact topic key. Another key or an original raw message can reintroduce similar meaning. The UI says original chats remain. There is no semantic erasure guarantee or restore-suppression UI; tombstone metadata/backups require a separate retention policy.',True)

chapter('18 / Deletion, with a concrete rollback','Source delete hone par us par based note ki validity bhi change hoti hai. Sirf vector delete karna enough nahi hai.')
table(['Timeline','Stored revisions / result'],[['Chat A: I prefer Hinglish.','P/v1 = Hinglish, source A.'],['Chat B: Prefer English now.','P/v2 = English. Source dependencies conservatively include earlier sources.'],['Delete chat B','Invalidate/scrub v2. P current becomes newest valid v1, but root version advances to v3. Queue v3 projection.'],['Delete chat A instead','Both dependent revisions can become invalid. Hide/blank current profile; queue vector deletion.'],['Manual edit: Prefer concise English.','Manual assertion has no old source links. It can remain when earlier source chats are deleted.']],[184,W-184])
para('Conservative source inheritance avoids retaining a merged note after its source disappears. It may remove a later combined note even when part could stand alone. That is a safety/precision trade-off, not a perfect selective fact-deletion engine.')
sub('Delete racing with a vector write')
para('The current-state projection transaction reads the memory and holds the read lock across the external operation. Deletion waits, then invalidates/queues the next state. Old queued projection jobs read current SQL, so they do not intentionally replay old text. SQL recall checks reject stale versions while cleanup catches up.')
box('What remains after deletion?','Scrubbed roots, keys, source identifiers and durable job metadata can remain to support suppression and cleanup. This implementation is not hard erasure of every metadata field, backups or logs. Do not promise that in an interview.')

chapter('19 / SQL indexes, DI and clean boundaries','SQL index book ka index jaisa hai. Vector embedding meaning ka numerical representation hai. Dono alag cheezein hain.')
table(['Constraint/index','Purpose'],[['Unique source-message extraction job','Avoid scheduling duplicate extraction jobs for the same source row.'],['Unique memory topic root','Companion + scope + scope ID + key identifies one topic/projection.'],['Unique memory revision/version','Avoid two revisions with the same version for one root.'],['Unique memory-ID/target-version job','Avoid duplicate durable projections for a revision.'],['Filtered unfinished due-work index','Help the worker find scheduled unfinished jobs.'],['Source conversation index','Find dependent revisions when a chat is deleted.']],[207,W-207])
para('These are relational indexes/constraints, not semantic search. The actual query plan and workload determine performance. The processor uses DbContext directly because EF already supplies querying and unit-of-work behaviour; a repository around every table would not automatically improve this boundary.')
sub('Service lifetimes')
para('Scoped: DbContext, chat services, extractor, context reader, processor and management service. Singleton: Qdrant network client, embedding client and managed vector service. Hosted workers live with the host and create scopes. A singleton client can serve many owners safely only because requests enforce scope.')

chapter('20 / Streaming, identity and the frontend','Streaming ka matlab persistence skip karna nahi. Done event success ka signal hai; sirf connection close hona success nahi.')
table(['Part','Implemented behaviour'],[['Identity','ASP.NET Core Identity endpoints; protected bearer and refresh tokens, not a custom JWT issuer.'],['Ownership','Read NameIdentifier from authenticated claims; filter SQL/API operations.'],['SSE','start -> delta(s) -> done; late failure can emit error.'],['Partial response','Save generated nonempty text in finally using CancellationToken.None. No assistant raw index job if incomplete.'],['UI session','Session IDs and AbortControllers keep deltas tied to the initiating pane.'],['Memory controls','List/edit/Forget APIs; version conflicts; profile-use state restored from conversation history.']],[135,W-135])
para('The frontend normalizes stored role names to its numeric message convention. It retains existing Markdown rendering and auth refresh flow. Profile toggle changes apply on the next submitted message; it does not turn a chat into an incognito/no-storage mode.')
box('Security maturity','Tokens in localStorage are a portfolio convenience with XSS exposure. Real deployment needs an appropriate auth/cookie strategy, TLS, rate limits, secret handling and dependency remediation. Mapped password/email routes alone do not prove a configured email sender.')

chapter('21 / Configuration and local infrastructure','Nonsecret values appsettings.json se IConfiguration ke through aate hain. Passwords committed example mein nahi rakhte.')
table(['Section','What it controls'],[['Memory:Managed','Enabled flag, separate collection, extraction source bounds, candidate/recall/score limits, search/poll/attempt/timeout/reservation/retry values.'],['Memory:Indexing / Retrieval','Existing raw worker and raw fallback settings. Recent19 remains the tested fixed window.'],['Ollama','Endpoint, chat model, embedding model, optional Think and optional separate MemoryModel.'],['Qdrant','Host and gRPC port. Managed collection initialization validates dimension and Cosine.'],['Telemetry','Service/exporter switches; standard OTEL exporter environment variables.']],[148,W-148])
code('Memory__Managed__RecallLimit=2\nMemory__Managed__ProcessingTimeoutSeconds=120\nOllama__MemoryModel=your-compatible-extraction-model\n\n# Apply schema before starting the new API\ndotnet ef database update\ndotnet run --launch-profile http')
para('The committed appsettings.Example.json is a template; it is not loaded automatically. Local appsettings.json is gitignored. Production values can come from environment/secret injection. Startup validates ranges, distinct collections and reservation > timeout. Restart to apply settings.')
para('Compose manages Qdrant only; the existing SQL container is separate. Qdrant uses a named volume. The existing SQL container has no mounted data volume, so preserve it and plan backup/persistence before a production deployment.')

chapter('22 / Monitoring: what each signal means','Queue complete hona aur memory fact correct hona alag metrics hain. Counter semantic accuracy prove nahi karta.')
table(['Signal','Meaning / caution'],[['Traces and logs','HTTP/model timings and safe status/error types. Sensitive prompt/response telemetry is disabled.'],['Raw indexing counters','Durably completed work and guarded failure transitions.'],['Raw duration histogram','Attempt path includes SQL transaction/external write/ack; not pure embedding latency.'],['Managed completed/failures','Counters labelled only by extract/index kind. Completion is recorded after processor commit.'],['Pending gauges','SQL unfinished nonterminal jobs, including locks/future retries; excludes terminal failures.'],['Future signals','Oldest backlog age, quality outcomes, retrieval/extraction latency breakdowns and alerting.']],[162,W-162])
para('Metrics use the AICompanion2.Memory meter. Do not add private message text or high-cardinality user IDs as labels. A shared backlog gauge should not be summed across replicas reporting the same database.')
box('Evidence boundary','Earlier live work verified local logs/traces and accepted actual OTLP metric exports. The new instrument paths use the same meter. A full visual new-chart dashboard walkthrough was not completed; do not equate registration, emission and a visible chart.')

chapter('23 / Tests and live evidence','Fake model exact input pakadta hai. Real SQL locking aur GUID behaviour prove karta hai. Live model language understanding ka smoke check deta hai.')
table(['Check','What it establishes'],[['80 xUnit cases','0 failures/skips. Includes earlier raw paths plus new extraction, revision, scope, opt-out, controls and projection tests.'],['18 real SQL Server cases','13 earlier raw tests + 5 new extraction/order/concurrency/retry cases. Temporary isolated databases only.'],['Normal/stream parity','Fake client captures persona/reference + exact m06..m25 sequence, current once; profile on/off checked.'],['Real local dependencies','Created facts/preferences; corrected one topic; independent second topic; fresh-chat profile without event leakage; long recall beyond recent window.'],['Vector inspection','Active live point versions match SQL; no text payload. 4 extraction and 10 projection jobs completed in the synthetic scenario.'],['Retained data','Earlier portfolio demo remains 40 messages and 40 raw points.']],[160,W-160])
para('The long live demo inserted 30 neutral alternating rows directly in SQL to move facts out of the recent window. Those filler rows were not claimed as 30 real model calls. The subsequent real normal chat answered Beta Thursday and Acme Friday.')
box('Known validation limits','A broad accuracy/privacy set, real forced-kill/network fault campaign, load benchmark and complete new-modal visual/accessibility walkthrough are not done. Frontend TypeScript/build/lint and live APIs passed. Three inherited backend dependency warnings remain.',True)

chapter('24 / Source map and a practical demo','File names yaad karne se pehle responsibility samjho. Har feature ka source aur test dono dikhana seekho.')
table(['Open this','Understand this'],[['services/ChatServices.cs','Owner checks, atomic source/jobs, SQL recent window, reference block, normal/stream persistence.'],['services/ManagedMemory/OllamaMemoryExtractor.cs','Prompt and strict JSON plan request.'],['ManagedMemoryProcessor.cs / ManagedMemoryWorker.cs','Validation/apply/current-state projection versus durable orchestration/claim/retry.'],['ManagedMemoryContext.cs / QdrantManagedMemoryVectors.cs','Read SQL profile, search/filter/version-check, vector storage.'],['ManagedMemoryLifecycle.cs / MemoryManagementService.cs','Source deletion rollback, manual edits, suppression and view models.'],['model/ManagedMemory.cs / Data/CompanionDbContext.cs','Entities, SQL relationships, unique/filter indexes and enqueue helpers.'],['controller/MemoryController.cs / frontend/.../MemoryPanel.tsx','Authenticated controls and user-facing memory manager.'],['tests/.../ManagedMemoryTests.cs','Synthetic and real-SQL regressions for the new feature.']],[223,W-223])
sub('A five-minute demo')
para('State a language/style preference and two independent interview facts. Wait/refresh the memory panel. Correct one date and show its version change. Open a fresh chat: the profile follows, the interview events do not. Show long recall, edit/Forget and a stale-version rejection. Explain one failure path and one honest limit.')

chapter('25 / What to improve next','Ab aur features ka rabbit hole nahi. Pehle fact quality, token budget aur operations ki important gaps measure karo.')
table(['Priority','Concrete next work'],[['1. Quality','Evaluate false profile promotion, multilingual correction, negation, reference resolution, duplicate topics, consent and sensitive facts.'],['2. Context budget','Bound the total prompt, including long assistant replies and reference/raw fallback, with an explicit truncation policy.'],['3. Operations','Failed-job inspection/replay, retention, failure classification, jitter and backlog-age alerts.'],['4. Performance/deployment','Shared model contention, transaction duration, crash/fault/load testing, backups/persistent SQL volume, TLS/rate limits/secrets.'],['5. Privacy/product decisions','Explicit approval if appropriate, semantic forgetting, restore/suppression controls and complete erasure/retention policy.']],[126,W-126])
para('Rolling summaries, reranking, hybrid search, query rewriting, user-wide recall and model-weight learning remain future work. Do not describe the new topic notes as a complete rolling-summary feature.')
box('Short project pitch','I bounded recent history in SQL, then added durable background memory. The system extracts separate grounded conversation notes and a limited companion profile, versions them in SQL and projects them into Qdrant. Ownership, source consent, revisions and deletion are enforced around retrieval. I tested specific boundaries and can explain the remaining quality and operational risks.')

# --- Updated question bank, preserving all earlier topic coverage ---
bank=json.loads((ROOT/'docs/interview-bank.json').read_text())
groups=[(1,'Project story'),(5,'Architecture'),(10,'API and Identity'),(15,'SQL and EF Core'),(22,'Recent-history correctness'),(27,'Embeddings and Qdrant'),(33,'Retrieval and context'),(40,'BackgroundService and lifetimes'),(45,'Durable outbox'),(50,'Claims and concurrency'),(55,'Retry and recovery'),(61,'Deletion'),(67,'Streaming and UI'),(73,'Configuration and infrastructure'),(78,'Monitoring'),(83,'Tests and evidence'),(89,'Troubleshooting'),(96,'Security and scaling'),(101,'Demonstration and ownership'),(104,'New memory: scope and evidence'),(109,'New memory: consistency and controls'),(114,'New memory: storage and lifecycle'),(119,'New memory: limits and operations'),(124,'New memory: explanation and evaluation')]
starts=dict(groups)
for item in bank:
    n=item['number']
    if n in starts:
        chapter(f'Interview {groups.index((n,starts[n]))+1:02d} / {starts[n]}',newpage=(n==1))
        if n==1:para('All 103 earlier question topics are updated for this architecture. Questions 104-128 focus on the new two-layer memory. Each question has an interviewer follow-up and answer. Rehearse in your own words; do not claim unverified production results.')
    block=[p(f'Q{n:03d}. {item["question"]}','q'),p(item['answer']),p('Interviewer follow-up: '+item['followup'],'q'),p(item['followupAnswer'],'follow'),Spacer(1,7)]
    story.append(KeepTogether(block))

chapter('Final revision sheet','SQL truth hai. Vector candidate hai. LLM proposal hai. Worker durable retry hai. Scope aur source consent server enforce karta hai.')
table(['Say this','Remember the boundary'],[['Recent context','19 previous + current once; persona separate; memory block is additional.'],['Two memory scopes','Conversation topics stay in the chat; limited profile crosses chats only for same owner/companion.'],['Extractor','LLM proposes create/update/no-op; server validates quotes, IDs, scope and consent. No semantic infallibility.'],['Updates','Stable root ID, incremented version, new revision/evidence and projection job.'],['Consistency','Atomic SQL state/jobs; external index eventual. Current-state/idempotent writes; token/expiry guards.'],['Delete/Forget','Forget saved note is not source transcript erasure. Source deletion invalidates dependencies and queues cleanup.'],['Worker basics','BackgroundService + ExecuteAsync + IServiceScopeFactory + scoped DbContext + cancellation + logging/config.'],['Evidence','80 tests, 18 SQL Server cases; live local scope/update/long recall/control demo. Build/lint pass.'],['Limits','No complete token budget, broad quality benchmark, production load guarantee or complete visual modal audit.']],[128,W-128])
sub('Glossary in plain language')
para('Projection: current derived view of source facts. Revision: a saved version of a note. Provenance: which source turns support it. Outbox: durable instructions saved with authoritative changes. Lease: temporary ownership that expires. Idempotent: repeating the operation does not create duplicate effects. Eventual consistency: the external index catches up after SQL commit. RAG: retrieving data into a model request, not training weights.')
para('Full implementation and evidence notes: docs/two-layer-memory.md, docs/memory-status.md and docs/validation/two-layer-memory.md. The guide and question bank are repository artifacts; example identities are synthetic and credentials are excluded.')

doc=Guide(str(OUT),pagesize=A4,rightMargin=46,leftMargin=46,topMargin=53,bottomMargin=49,title='AI Companion 2 - Complete Architecture and Two-Layer Memory',author='AI Companion 2 project documentation')
doc.addPageTemplates([PageTemplate(id='main',frames=[Frame(46,49,W,H,id='body',leftPadding=0,rightPadding=0,topPadding=0,bottomPadding=0)],onPage=page)])
doc.multiBuild(story)
print(OUT)
