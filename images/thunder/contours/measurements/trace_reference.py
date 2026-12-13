"""Manual trace of geometric boundaries on original 1672 x 941 artwork.

Subpixel source coordinates are recovered from the uniformly enlarged 2x nose
and other labelled crops. They are independent of any model projection.
"""
import json
from pathlib import Path
D=Path(__file__).parent
def points(seq,x=0,y=0,k=1,margin=0):
 return [[round(x+(u-margin)/k,2),round(y+(v-margin)/k,2)] for u,v in seq]
def nose(seq):return points(seq,573,335,2)
def roof(seq):return points(seq,320,200,1.6,40)
def side(seq):return points(seq,65,300,1.2,40)
def bumper(seq):return points(seq,850,400,2,40)
paths={}
def add(name,poly,tolerance,confidence,landmark):
 paths[name]=dict(points=poly,trace_uncertainty_px=tolerance,confidence=confidence,landmark=landmark)
# Cab: surface eave, glazing seats and physical panel creases.
add('roof',roof([(218,86),(225,78),(240,74),(261,72),(470,73),(489,77),(504,83),(520,86),(646,86),(792,91),(847,95),(859,100),(874,113)]),4,'high','Outermost rolled roof eave, near rear to near A pillar then far A pillar. Raised roof surface and background have a small shared dark border.')
add('header',roof([(536,106),(548,107),(762,109),(850,113),(867,119),(884,135)]),2.5,'high','Inner painted-to-tinted boundary on windscreen header, near to far, including short far corner.')
add('glass_near',roof([(610,271),(604,266),(584,232),(563,196),(539,154),(526,126),(524,113),(530,107),(536,106)]),2.0,'high','Near side of windscreen opening at glass seat from sill to header.')
add('glass_far',roof([(884,135),(926,176),(963,212),(1008,248),(1029,265)]),2.5,'medium','Far side glass seat; far mirror partly covers lowest edge.')
add('cowl',roof([(1029,265),(1025,266),(950,264),(879,263),(768,266),(678,267),(622,271),(610,271)]),4.0,'medium','Lower glazing seat; wiper sweeps sit above it and obscure short segments.')
add('side_glass',roof([(245,296),(248,278),(266,185),(283,124),(287,118),(445,119),(458,124),(471,144),(530,249),(539,265),(534,292),(245,296)]),3.5,'medium','Near side window aperture; lower A portion partly behind mirror.')
add('belt',points([(407,367),(437,366),(489,368),(545,371),(587,373),(617,374)]),4.5,'medium','Near door shoulder under side glass. Broken by handle/mirror; passive continuation only across short hidden areas.')
add('rocker',points([(183,452),(238,459),(332,470),(431,480),(520,488),(548,486)],277,309,850/484),4,'high','Physical running-board face break below the painted rocker. The upper door seam sits above this raised metal step.')
# Outer armour line: outer-to-painted boundary. Inner: lower/front
# edge of the returned lip against the shadow of the open well.
add('arch_front_outer',points([(65,484),(92,427),(144,263),(185,190),(206,142),(291,50),(307,40),(330,39),(591,59),(714,70),(749,77),(783,127),(816,213),(835,287)],553,392,2.5),3.5,'high','Near black armoured panel outer edge, aft leg to forward termination at wing. Includes broad flat brow and trailing leg.')
add('arch_front_inner',points([(134,492),(158,411),(219,215),(226,207),(304,130),(316,122),(458,131),(555,140),(620,156),(651,168),(680,196),(717,251),(746,294)],553,392,2.5),4,'medium','Near front black armour lower edge at liner return. The tyre occludes the very bottom left leg.')
add('arch_rear_outer',points([(173,447),(141,412),(136,356),(137,318),(220,118),(273,53),(287,45),(563,56),(619,62),(631,67),(666,101),(797,443),(814,472)],70,386,3),2.5,'high','Near rear dark armour upper/outside edge against the painted bedside.')
add('arch_rear_inner',points([(195,444),(169,442),(162,347),(179,289),(232,157),(249,150),(467,165),(525,175),(547,190),(572,236),(670,441)],70,386,3),3.5,'medium','Rear arch opening lip. Lower front is darker against the liner.')
add('bonnet_shoulder',nose([(250,37),(335,44),(440,53),(549,67),(630,81),(711,99),(779,115),(815,126),(845,140),(881,161)]),3.5,'medium','Upper break on near raised bonnet side above the nearly vertical hem. It crosses olive, brown and charcoal patches. Fades into the rounded scuttle end.')
add('bonnet_ridge',nose([(426,27),(519,31),(604,41),(690,54),(758,69),(795,82),(865,99),(934,115),(991,129),(1040,149)]),5,'medium','Higher crown break around the near shoulder of the raised central crown, with diffuse leading/rear transitions. Camouflage does not define it.')
add('bonnet_hem',nose([(244,35),(242,48),(242,70),(255,75),(343,82),(460,96),(585,109),(671,122),(750,140),(815,160),(826,174),(840,198)]),2.5,'high','Lower longitudinal near bonnet return: dark body seam beneath raised lid, rolling down toward the inner headlamp corner.')
add('wing_outer_break',nose([(84,224),(123,190),(176,149),(207,132),(266,137),(357,144),(473,153),(557,166),(633,177),(665,181)]),3,'high','Independent painted shoulder immediately above the bolted arch armour and near headlamp.')
add('bonnet_leading',nose([(882,163),(898,161),(1000,156),(1068,152),(1130,148),(1177,133)]),2.5,'high','Front break where upper bonnet returns over grille; chosen line crosses painted patches and continues to far corner.')
add('fascia_top',nose([(588,183),(611,183),(666,188),(724,191),(790,198),(833,201),(840,203)]),2.5,'high','Near upper lamp brow; painted face to black aperture transition, from near outer to near inner. Curved tip enters the hood hem.')
add('lamp',nose([(588,183),(610,184),(692,190),(784,198),(825,202),(822,218),(812,264),(802,316),(783,314),(719,297),(651,278),(626,267),(612,252),(591,202),(588,183)]),2,'high','Near headlamp aperture at the outer edge of its black pocket; includes wrap around paired reflectors.')
add('grille',nose([(881,399),(860,391),(857,381),(881,187),(884,169),(893,161),(1128,149),(1137,155),(1160,318),(1160,356),(1147,369),(912,388),(891,411),(881,399)]),4,'medium','Outer perimeter of raised grille surround, with shaped near lower step. Contrasting shell joins inner edges of lamp assemblies.')
add('bumper_top',points([(615,307),(536,316),(459,327),(398,331),(379,320),(244,314),(211,310),(187,304),(180,306)],800,393,850/430),2.5,'high','Bumper front upper edge from near side of central fairlead out across return, the break separating its front and upper faces.')
add('bumper_lower',bumper([(560,487),(481,495),(390,507),(327,517),(312,516),(277,501),(213,469),(167,450),(127,432)]),4,'medium','Bumper front lower edge, near centre opening toward swept cheek. Some black edge blends under panel.')
if __name__=='__main__':
 (D/'reference-lines.json').write_text(json.dumps(dict(source='codex-clipboard-9e3c795f-9089-4c5e-8b0a-cc3c6343242a.png',size=[1672,941],paths=paths),indent=2))
