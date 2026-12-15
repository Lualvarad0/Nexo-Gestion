import { ChangeDetectionStrategy, Component, Injectable, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { DIALOG_DATA, Dialog, DialogRef } from '@angular/cdk/dialog';
import { Overlay } from '@angular/cdk/overlay';
import { firstValueFrom } from 'rxjs';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';
import { ConfirmDialogService } from '../../shared/confirm-dialog';
import { CustomerVerification } from './customer-verification';
import { checkDocument, type IdentificationType } from './identification';

interface Missing {
  id:string;company:boolean;type:IdentificationType;name:boolean;number:boolean;mobile:boolean;email:boolean;address:boolean;
}
interface Saved {id:string;name:string;phone:string|null;idNumber:string}
const base='/api/v1/customers';
@Injectable({providedIn:'root'})
export class CustomerFlow {
  private readonly dialog=inject(Dialog);
  private readonly overlay=inject(Overlay);
  private readonly http=inject(HttpClient);
  private readonly confirm=inject(ConfirmDialogService);
  async quick(){
    const result=await firstValueFrom(this.dialog.open<Saved>(CustomerQuick,{
      ariaLabel:'Cliente rápido',width:'440px',maxWidth:'100vw',height:'100dvh',autoFocus:'input',
      positionStrategy:this.overlay.position().global().right('0').top('0')
    }).closed);
    return result?{id:result.id,nombre:result.name,identificacion:result.idNumber,telefono:result.phone,enTaller:0}:null;
  }
  async complete(id:string):Promise<'cancel'|'final'|'ready'|Saved>{
    try{
      const data=await firstValueFrom(this.http.get<Missing>(base+'/'+id+'/missing'));
      if(!data.name&&!data.mobile&&!data.email&&!data.address&&!data.number)return 'ready';
      const result=await firstValueFrom(this.dialog.open<Saved|'final'>(CustomerQuick,{
        ariaLabel:'Completa los datos para facturar',data:{...data,id},width:'460px',maxWidth:'96vw',autoFocus:'input'
      }).closed);
      return result??'cancel';
    }catch{
      await this.confirm.alert({tone:'warning',title:'No pudimos verificar los datos',message:'Intenta de nuevo antes de continuar.'});
      return 'cancel';
    }
  }
}

@Component({
  selector:'nx-customer-quick',
  changeDetection:ChangeDetectionStrategy.OnPush,
  imports:[LucideDynamicIcon,ReactiveFormsModule,CustomerVerification],
  templateUrl:'./customer-quick.html',styleUrl:'./customer-quick.css'
})
export class CustomerQuick {
  readonly icons=ICONS;
  readonly data=inject<Missing|null>(DIALOG_DATA);
  readonly ref=inject<DialogRef<Saved|'final'>>(DialogRef);
  private readonly http=inject(HttpClient);
  readonly company=signal(this.data?.company??false);
  readonly form=inject(NonNullableFormBuilder).group({name:'',number:'',mobile:'',email:['',Validators.email],address:''});
  readonly f=this.form.controls;
  readonly busy=signal(false);
  readonly error=signal('');
  get type():IdentificationType{
    if(this.data?.type==='Pasaporte'||this.data?.type==='Exterior')return this.data.type;
    return this.company()?'Ruc':this.f.number.value.length===13?'RucNatural':'Cedula';
  }
  async save(){
    const v=this.form.getRawValue(), d=this.data;
    if(this.busy())return;
    if((!d||d.name)&&!v.name.trim())return this.error.set('Escribe el nombre del cliente.');
    if((!d||d.mobile)&&!/^(?:593|0)?9\d{8}$/.test(v.mobile.replace(/\D/g,'')))return this.error.set('Revisa el celular.');
    if((d?.number||v.number.trim())&&!checkDocument(this.type,v.number).valida)return this.error.set('Revisa la identificación.');
    if(d && (d.email&&(!v.email||this.f.email.invalid)||d.address&&!v.address.trim()))return this.error.set('Completa los datos para la factura.');
    this.busy.set(true);
    this.ref.disableClose=true;
    try{
      const result=await firstValueFrom(this.http.post<Saved>(d?base+'/'+d.id+'/missing':base+'/quick',{...v,type:this.type,company:this.company()}));
      this.ref.close(result);
    }catch(e){this.error.set((e as {error?:{detail?:string}}).error?.detail??'No pudimos guardar el cliente.');}
    finally{this.ref.disableClose=false;this.busy.set(false);}
  }
}
