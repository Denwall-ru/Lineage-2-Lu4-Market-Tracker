const fs = require('node:fs/promises');
const root = 'LU4-Market-Tracker/';
const base = 'https://mw2.wiki';
const indexUrl = base + '/lu4-gamma/search/result?Search%5Bsearch_type%5D=3&per_page=100';
const itemLink = /<a\b[^>]*href="(\/lu4-gamma\/item\/(\d+)(?:-[^"?#]*)?)"[^>]*>([\s\S]*?)<\/a>/g;
const decode = value => value.replace(/&(?:#(\d+)|(amp|quot|apos|nbsp|lt|gt));/g, (entity, number, name) =>
  number ? String.fromCodePoint(Number(number)) : ({amp:'&',quot:'"',apos:"'",nbsp:' ',lt:'<',gt:'>'})[name]).trim();
function readLink(match) {
  const title = match[3].match(/class="item-name__class-\d+">([^<]+)</)?.[1] ??
    match[3].match(/class="item-name__content">\s*([^<]+)/)?.[1] ??
    match[3].match(/<img[^>]*alt="([^"]+)"/)?.[1];
  if (!title) return null;
  return {id:match[2],name:decode(title),wiki:base+match[1], grade:match[3].match(/class="item-grade">([^<]+)/)?.[1]};
}
function nameKey(title) {
  return title.toLowerCase().replace(/^recipe\s*:\s*/,'').replace(/\(\d+%\)\s*$/,'')
    .replace(/^sealed\s+/,'').replace(/[^a-z0-9]/g,'');
}
async function request(url) {
  let error;
  for (let attempt=0;attempt<3;attempt++) {
    try {
      const response=await fetch(url,{signal:AbortSignal.timeout(12000)});
      if(response.ok) return response.text();
      error=Error(response.status+' '+url);
      if(response.status===404) break;
    } catch (problem) {error=problem;}
    await new Promise(resolve=>setTimeout(resolve,300*(attempt+1)));
  }
  throw error;
}
async function pool(items, fn, size=6) {
  let index=0;
  await Promise.all(Array.from({length:size}, async()=> {
    while(index<items.length) {
      await fn(items[index++]);
      await new Promise(resolve=>setTimeout(resolve,110));
    }
  }));
}
function parseRecipe(html, link) {
  const start=html.indexOf('<div class="recipe_content"');
  const end=html.indexOf('<div class="recipe_result"',start);
  if(start<0||end<0) throw Error('Recipe block not found: '+link.wiki);
  const section=html.slice(start,end);
  const result=html.slice(end,html.indexOf('<div class="items_nav',end));
  const resultStart=result.search(/class="stat_name">\s*(?:Результат|Result)\s*<\/div>/);
  if(resultStart===-1) throw Error('Recipe result not found: '+link.wiki);
  const resultLink=[...result.slice(resultStart).matchAll(itemLink)][0];
  const resultItem=resultLink&&readLink(resultLink);
  const resultImage=resultLink?.[3].match(/<img\s+src="(\/(?:i64|icon64)\/[\w.-]+\.png)"/)?.[1];
  const yieldText=resultLink?.[3].match(/\(([\d\s,]+)\s*(?:шт\.|pcs?\.?)\)/i)?.[1];
  const output=yieldText?Number(yieldText.replace(/[^\d]/g,'')):1;
  const chance=Number(result.match(/(?:Шанс успеха|Success Rate)\s*<\/div>\s*<span[^>]*>\s*(\d+)%/i)?.[1]||0);
  const stack=[];
  const ingredients=[];
  const nested=new Map();
  let depth=0;
  let current=null;
  const tokens=/<div\b[^>]*>|<\/div\s*>|<a\b[^>]*href="\/lu4-gamma\/item\/[^"]*"[^>]*>[\s\S]*?<\/a>|<span class="material-amount" data-initial-amount="\d+">/g;
  for(const [token] of section.matchAll(tokens)) {
    if(token.startsWith('<div')) {
      const accordion=/\bclass="accordion"/.test(token);
      const expandable=/\bclass="accordion-collapse\s/.test(token);
      if(expandable && current===null && nested.has(depth)) nested.get(depth).craftable=true;
      stack.push(accordion);
      if(accordion)depth++;
    } else if(token.startsWith('</div')) {
      if(stack.pop()) {nested.delete(depth);depth--;}
    } else if(depth>0) {
      if(token.startsWith('<a')) {
        const match=[...token.matchAll(itemLink)][0];
        current=match&&readLink(match);
      } else if(current) {
        const entry={...current,count:Number(token.match(/amount="(\d+)"/)[1])};
        if(depth===1) ingredients.push(entry);
        nested.set(depth,entry);
        current=null;
      }
    }
  }
  if(!resultItem||!ingredients.length||output<1||chance<1||chance>100) throw Error('Incomplete recipe: '+link.wiki);
  return {id:resultItem.id,recipeId:link.id,name:resultItem.name,grade:resultItem.grade,wiki:link.wiki,
    resultWiki:resultItem.wiki,resultImage,output,chance,ingredients};
}
async function main() {
  const baseRecipes=JSON.parse(await fs.readFile(root+'crafting.json','utf8')).recipes.filter(recipe=>!recipe.category);
  const equipment=JSON.parse(await fs.readFile(root+'equipment.json','utf8')).items;
  const equipped=equipment.filter(item=>item.equipment==='weapon'||item.equipment==='armor-part');
  const exact=new Map(equipped.map(item=>[item.id,item]));
  const names=new Map();
  for(const item of equipped) {
    const key=nameKey(item.name);
    if(!names.has(key)) names.set(key,item.equipment);
  }
  const index=new Map();
  let next=indexUrl;
  let pages=0;
  while(next) {
    const html=await request(next);
    for(const match of html.matchAll(itemLink)) {
      if(!match[1].includes('-recipe-')) continue;
      const link=readLink(match);
      if(link && /^Recipe\s*:/i.test(link.name)) index.set(link.id,link);
    }
    const href=html.match(/<li class="next"><a href="([^"]+)"/)?.[1];
    next=href?new URL(decode(href),base).href:null;
    if(++pages>30) throw Error('Too many recipe index pages');
    await new Promise(resolve=>setTimeout(resolve,130));
  }
  const candidates=[...index.values()].filter(link=>names.has(nameKey(link.name)));
  console.log('Index pages:',pages,'Recipes:',index.size,'Equipment candidates:',candidates.length);
  const recipes=[];
  const errors=[];
  await pool(candidates,async link=>{
    try {
      const entry=parseRecipe(await request(link.wiki),link);
      const matched=exact.get(entry.id);
      if(matched) entry.category=matched.equipment==='weapon'?'weapon':'armor';
      else if(/^Sealed /i.test(entry.name)&&names.get(nameKey(entry.name))==='armor-part') entry.category='armor';
      else return;
      recipes.push(entry);
    } catch(error) {errors.push(error.message);}
  });
  const corrected=[];
  await pool(baseRecipes,async item=>{
    try {const entry=parseRecipe(await request(item.wiki),{wiki:item.wiki,id:item.wiki.match(/\/item\/(\d+)/)[1]});
      if(entry.id!==item.id||entry.chance!==100) throw Error('Resource recipe changed: '+item.name);
      delete entry.recipeId;
      corrected.push(entry);
    } catch(error) { errors.push(error.message); corrected.push(item); }
  },4);
  const known=new Set(corrected.map(recipe=>recipe.id));
  const supplemental=[];
  const tried=new Set();
  let wave=recipes.concat(corrected);
  while(wave.length) {
    const needed=new Map();
    for(const recipe of wave) for(const entry of recipe.ingredients)
      if(entry.craftable&&!known.has(entry.id)&&!tried.has(entry.id)) needed.set(entry.id,entry);
    if(!needed.size) break;
    wave=[];
    await pool([...needed.values()],async item=>{
      tried.add(item.id);
      const choices=[...index.values()].filter(link=>nameKey(link.name)===nameKey(item.name));
      for(const link of choices) {
        try {
          const entry=parseRecipe(await request(link.wiki),link);
          if(entry.id!==item.id||entry.chance!==100) continue;
          delete entry.recipeId;
          entry.category='component';
          known.add(entry.id);supplemental.push(entry);wave.push(entry);break;
        } catch(error) {errors.push(error.message);}
      }
    },4);
  }
  const armorImages=new Map();
  for(const recipe of recipes.filter(row=>row.category==='armor')) {
    const icon=exact.get(recipe.id)?.icon||recipe.resultImage?.split('/').pop();
    if(icon) armorImages.set(icon,recipe.resultImage);
  }
  const availableIcons=new Set();
  await pool([...armorImages],async ([icon,path])=>{
    const target=root+'icons/'+icon;
    try { await fs.access(target); }
    catch {
      try {
        if(!path) return;
        const response=await fetch(base+path,{signal:AbortSignal.timeout(12000)});
        const image=Buffer.from(await response.arrayBuffer());
        if(!response.ok||image.subarray(0,8).toString('hex')!=='89504e470d0a1a0a') throw Error('Invalid PNG '+icon);
        await fs.writeFile(target,image);
      } catch(error) {errors.push(error.message);return;}
    }
    availableIcons.add(icon);
  },4);
  for(const recipe of [...recipes,...corrected,...supplemental]) {
    if(recipe.category==='armor') {
      const icon=exact.get(recipe.id)?.icon||recipe.resultImage?.split('/').pop();
      if(availableIcons.has(icon)) recipe.icon=icon;
    }
    delete recipe.resultImage;
    for(const ingredient of recipe.ingredients) {delete ingredient.craftable;delete ingredient.grade;}
  }
  recipes.sort((a,b)=>a.name.localeCompare(b.name)||b.chance-a.chance||+a.recipeId-+b.recipeId);
  corrected.sort((a,b)=>+a.id-+b.id);
  supplemental.sort((a,b)=>+a.id-+b.id);
  const counts=recipes.reduce((a,r)=>(a[r.category]=(a[r.category]||0)+1,a),{});
  console.log('Imported',counts,'components',supplemental.length,'resource yields',corrected.filter(r=>r.output!==1).map(r=>[r.name,r.output]),'errors',errors.length);
  if(errors.length)console.log(errors.slice(0,30));
  if((counts.armor||0)<100||(counts.weapon||0)<150)throw Error('Equipment import size too small');
  await fs.writeFile(root+'crafting.json',JSON.stringify({recipes:[...corrected,...supplemental,...recipes]},null,2)+'\n');
}
main().catch(error=>{console.error(error);process.exitCode=1;});
