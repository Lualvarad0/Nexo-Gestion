import { ChangeDetectionStrategy, Component, Injectable, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { LucideDynamicIcon } from '@lucide/angular';
import { Api, ApiError } from '../../api/core';
import { AuthStore } from '../../core/auth/auth-store';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { ICONS } from '../../shared/icons';
import { BrandVersion } from '../../layout/shared/brand';
import { Toaster } from '../../shared/toaster';
import { checkDocument, inferDocument } from '../customers/identification';

interface Office { id:string|null; name:string; address:string; phone:string; manager:string; main:boolean }
interface Identity {
  name:string; legalName:string; taxId:string; address:string; city:string; phone:string;
  whatsApp:string; email:string; website:string; hours:string; zone:string; branches:Office[];
}
interface Draft { rowVersion:number; slug:string; logo:string|null; identity:Identity }
const endpoint = '/settings/configuration';
@Injectable({providedIn:'root'})
class CompanyCache {
  private readonly api = inject(Api);
  private readonly cache = new Map<string,Draft>();
  async read(id:string, refresh=false) {
    const draft = (!refresh && this.cache.get(id)) || await firstValueFrom(this.api.get<Draft>(endpoint));
    this.cache.set(id,draft);
    return structuredClone(draft);
  }
  async save(id:string, body:object) {
    const saved = await firstValueFrom(this.api.put<Draft>(endpoint,body));
    this.cache.delete(id);
    return saved;
  }
}

@Component({
  selector:'nx-company-config', imports:[ReactiveFormsModule, RouterLink, LucideDynamicIcon],
  templateUrl:'./company-config.html', styleUrl:'./company-config.css',
  changeDetection:ChangeDetectionStrategy.OnPush,
  host:{ '(window:beforeunload)':'leaving($event)' },
})
export class CompanyConfig {
  private readonly auth = inject(AuthStore);
  private readonly brand = inject(BrandVersion);
  private readonly cache = inject(CompanyCache);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly dialogs = inject(ConfirmDialogService);
  private readonly toast = inject(Toaster);
  readonly section = inject(ActivatedRoute).snapshot.data['section'] as string;
  readonly icons = ICONS;
  readonly tabs = [
    ['empresa','Empresa',ICONS.building],['servicio-tecnico','Servicio técnico',ICONS.wrench],
    ['documentos','Documentos',ICONS.file],['mensajes','Mensajes',ICONS.mail],
    ['recordatorios','Recordatorios',ICONS.bell],['ventas','Ventas e impuestos',ICONS.receipt],['plan','Plan y límites',ICONS.users],
  ] as const;
  readonly legacy:Record<string,string> = {documentos:'comprobante',mensajes:'whatsapp',recordatorios:'recordatorios',ventas:'pagos', 'servicio-tecnico':'ordenes'};
  readonly branches = this.fb.array<ReturnType<typeof this.office>>([]);
  readonly identity = this.fb.group({
    name:['',Validators.required],legalName:['',Validators.required],taxId:'',address:'',city:'',phone:'',whatsApp:'',
    email:['',[Validators.required,Validators.email]],website:'',hours:'',zone:'',branches:this.branches,
  });
  readonly fields = [
    ['name','Nombre comercial'], ['legalName','Razón social'], ['taxId','RUC'], ['city','Ciudad'], ['address','Dirección'],
    ['phone','Teléfono'], ['whatsApp','WhatsApp de atención'], ['email','Correo'], ['website','Sitio web'], ['hours','Horario de atención'],
  ] as const;
  readonly zones = Array.from(new Set(['America/Guayaquil','Pacific/Galapagos','UTC',...Intl.supportedValuesOf('timeZone')]));
  readonly original = signal<Draft|null>(null);
  readonly logo = signal<string|null>(null);
  readonly changed = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly ruc = computed(() => {
    const n = this.number();
    if (!n) return null;
    return n.length !== 13 || n === '9999999999999' ? {valida:false,mensaje:'Escribe un RUC de 13 dígitos.'} : checkDocument(inferDocument(n),n);
  });
  private readonly number = signal('');
  private readonly company = this.auth.workspace()!.id;
  constructor(){
    this.identity.valueChanges.subscribe(() => this.refreshChanges());
    void this.load();
  }
  private office(o:Office) {
    return this.fb.group({id:this.fb.control<string|null>(o.id),name:[o.name,Validators.required],address:o.address,phone:o.phone,manager:o.manager,main:o.main});
  }
  addBranch(){
    this.branches.push(this.office({id:null,name:'',address:'',phone:'',manager:'',main:!this.branches.length}));
  }
  private refreshChanges(){
    this.number.set(this.identity.controls.taxId.value);
    const d=this.original();
    this.changed.set(!!d && (this.logo()!==d.logo || JSON.stringify(this.identity.getRawValue())!==JSON.stringify(d.identity)));
  }
  async load(force=false){
    this.error.set('');
    try { this.original.set(await this.cache.read(this.company,force)); this.discardDraft(); }
    catch(e){this.error.set((e as Error).message);}
  }
  discardDraft(){
    const d=this.original();
    if(!d) return;
    this.branches.clear({emitEvent:false});
    d.identity.branches.forEach(o=>this.branches.push(this.office(o),{emitEvent:false}));
    this.identity.reset(d.identity,{emitEvent:false});
    this.number.set(d.identity.taxId);
    this.logo.set(d.logo);
    this.changed.set(false);
    this.error.set('');
  }
  hasUnsavedChanges(){return this.changed();}
  leaving(e:BeforeUnloadEvent){if(this.changed())e.preventDefault();}
  choose(input:HTMLInputElement){
    const file=input.files?.[0];input.value='';
    if(!file)return;
    if(file.size>307200 || !['image/png','image/jpeg','image/webp'].includes(file.type)){
      this.toast.show('Usa PNG, JPG o WebP de hasta 300 KB.','err');return;
    }
    const reader=new FileReader();
    reader.onload=()=>{this.logo.set(String(reader.result));this.refreshChanges();};
    reader.readAsDataURL(file);
  }
  remove(){this.logo.set(null);this.refreshChanges();}
  async save(){
    const d=this.original();
    if(!d || this.busy() || this.auth.workspace()?.id!==this.company)return;
    this.error.set('');
    if(this.identity.invalid || this.ruc()?.valida===false){
      this.identity.markAllAsTouched();this.error.set('Revisa los datos de la empresa y las sucursales.');return;
    }
    this.busy.set(true);
    try {
      const saved=await this.cache.save(this.company,{rowVersion:d.rowVersion,identity:this.identity.getRawValue(),
        logo:this.logo()!==d.logo?this.logo():null,removeLogo:!!d.logo&&!this.logo()});
      this.original.set(saved);this.discardDraft();this.brand.revision.update(n=>n+1);
      this.toast.show('Configuración guardada.');
      await this.auth.refresh();
    } catch(e){
      if(e instanceof ApiError && e.status===409){
        if(await this.dialogs.confirm({title:'Otra persona cambió esta configuración',message:'Recarga para ver los últimos cambios. Se descartará tu edición local.',confirmText:'Recargar',tone:'warning'})==='confirm') await this.load(true);
      }else this.error.set((e as Error).message);
    }finally{this.busy.set(false);}
  }
}
