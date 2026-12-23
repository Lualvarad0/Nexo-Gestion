import { ChangeDetectionStrategy,Component,inject,signal,computed } from '@angular/core';
import { DatePipe } from '@angular/common';
import { A11yModule } from '@angular/cdk/a11y';
import { toSignal } from '@angular/core/rxjs-interop';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { HealthFeed,Service } from './health-feed';

@Component({
  selector:'nx-platform-status-page',
  imports:[DatePipe,A11yModule,LucideDynamicIcon],
  styleUrl:'./platform-status-page.css',
  templateUrl:'./platform-status-page.html',
  host:{'(document:keydown.escape)':'selected.set("")'},
  changeDetection:ChangeDetectionStrategy.OnPush
})
export class PlatformStatusPage {
  private dialogs=inject(ConfirmDialogService);
  readonly copied=signal('');
  readonly infra=computed(()=>{
    const r=this.report();
    if(!r)return [];
    const labels=['Migraciones','Tamaño de la base','Conexiones','Disco libre','Archivos subidos','Memoria','Contenedor de API','Entorno'];
    return [{label:'Versión',value:r.build.split('@')[0]},{label:'Commit',value:r.build.split('@')[1]},
      {label:'Despliegue',value:r.deployed?new Date(r.deployed).toLocaleString('es-EC'):'Sin registro'},
      ...labels.map(label=>({label,value:r.services.flatMap(s=>s.checks).find(c=>c.label===label)?.value??'Sin datos'}))];
  });
  async copy(){
    const r=this.report();
    if(!r)return;
    try{
      await navigator.clipboard.writeText(['Nexo · '+r.now,...this.infra().map(x=>x.label+': '+x.value),
        ...r.services.map(s=>s.name+' · '+s.state+' · '+s.ms+' ms')].join('\n'));
      this.copied.set('Copiado');
    }catch{this.copied.set('No se pudo copiar')}
    setTimeout(()=>this.copied.set(''),3000);
  }
  readonly pending=signal(false);
  readonly notice=signal('');
  async run(id:string,name:string){
    if(await this.dialogs.confirm({title:'Ejecutar ahora',message:'¿Quieres ejecutar «'+name+'» ahora?',confirmText:'Ejecutar',tone:'warning'})!=='confirm')return;
    this.pending.set(true);
    this.feed.http.post('/api/plataforma/estado/tareas/'+encodeURIComponent(id),{}).subscribe({
      next:()=>{this.pending.set(false);this.notice.set('Tarea en cola · '+name);this.feed.refresh.next()},
      error:()=>{this.pending.set(false);this.notice.set('No se pudo iniciar la tarea')}
    });
  }
  readonly feed=inject(HealthFeed);
  readonly report=toSignal(this.feed.stream);
  readonly icons=ICONS;
  readonly symbols:Record<string,typeof ICONS.mail>={
    api:ICONS.grid,db:ICONS.box,smtp:ICONS.mail,evolution:ICONS.inbox,jobs:ICONS.clock,
    signal:ICONS.users,push:ICONS.bell,files:ICONS.box,maps:ICONS.pin
  };
  readonly filter=signal('Todos');
  readonly selected=signal('');
  readonly period=signal(30);
  readonly issues=computed(()=>this.report()?.services.filter(s=>s.state!=='Operativo')??[]);
  readonly detail=computed(()=>this.report()?.services.find(s=>s.id===this.selected()));
  readonly visible=computed(()=>this.report()?.services.filter(s=>this.filter()==='Todos' ||
    (this.filter()==='Con aviso'?s.state!=='Operativo':s.external===(this.filter()==='Externos'))));
  readonly metrics=computed(()=>{
    const r=this.report();
    if(!r)return [];
    const p=r.periods.find(x=>x.n===this.period())!;
    return [
      {name:'Disponibilidad',value:p.up,unit:'%',hint:'Todos los servicios',values:p.trend},
      {name:'Respuesta de la API',value:p.p95,unit:'ms',hint:'Percentil 95',values:r.series['api']},
      ...['errors','completed','online'].map((key,i)=>({
        name:['Errores · 24 h','Tareas completadas','Conectados ahora'][i],value:r.counters[key],
        unit:'',hint:['Errores del servidor','Acumulado de Hangfire','Conexiones de soporte'][i],values:r.series[key]??[]
      }))
    ];
  });
  points(values:number[]){
    const lo=Math.min(...values), range=Math.max(...values)-lo;
    return values.map((v,i)=>[i*100/(values.length-1||1),range?26-23*(v-lo)/range:14].join(',')).join(' ');
  }
  note(s:Service){return s.checks.find(c=>c.state===s.state)?.value}
  count(state:string){return this.report()?.services.filter(s=>s.state===state).length}
}
